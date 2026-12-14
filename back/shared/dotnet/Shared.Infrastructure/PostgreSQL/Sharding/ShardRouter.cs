using System.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Shared.Configuration.Options;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

internal sealed class ShardRouter : IShardRouter
{
    private readonly IShardMapProvider _mapProvider;
    private readonly IShardDataSourceRegistry _registry;
    private readonly ILogger<ShardRouter> _logger;

    private readonly TimeSpan _maxMapAge;

    public ShardRouter(
        IShardMapProvider mapProvider,
        IShardDataSourceRegistry registry,
        IOptions<ShardingOptions> options,
        ILogger<ShardRouter> logger)
    {
        _mapProvider = mapProvider;
        _registry = registry;
        _logger = logger;

        _maxMapAge = TimeSpan.FromSeconds(options.Value.MaxMapAge);
    }

    public ShardRoute Resolve(
        string groupName,
        Guid entityId)
    {
        var map = _mapProvider.GetMap(groupName);

        if (IsOutdated(map))
        {
            throw new ShardRoutingException($"Shard map '{groupName}' is outdated.");
        }

        return ResolveRoute(map, entityId);
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        string groupName,
        Guid entityId,
        Func<NpgsqlConnection, NpgsqlTransaction,
            CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var retried = false;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var map = _mapProvider.GetMap(groupName);

            if (IsOutdated(map))
            {
                if (retried)
                {
                    throw new ShardRoutingException($"Shard map '{groupName}' is outdated.");
                }

                retried = true;

                await RefreshMapAsync(map, cancellationToken);

                continue;
            }

            ShardRoute route;
            try { route = ResolveRoute(map, entityId); }
            catch (ShardRoutingException) when (!retried)
            {
                retried = true;
                await RefreshMapAsync(map, cancellationToken);
                continue;
            }
            var operationStarted = false;

            try
            {
                await using var connection = await _registry.OpenPrimaryConnectionAsync(route.ConnectionKey, cancellationToken);
                await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

                await InitializeTransactionAsync(
                    connection,
                    transaction,
                    route,
                    cancellationToken);

                operationStarted = true;

                var result = await operation(
                    connection,
                    transaction,
                    cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                return result;
            }
            catch (PostgresException exception) when (!operationStarted && IsRoutingError(exception))
            {
                if (retried)
                {
                    throw new ShardRoutingException($"Routing failed for bucket {route.BucketId}.", exception);
                }

                retried = true;

                _logger.LogDebug(
                    "Refreshing shard map {GroupName}. Bucket: {BucketId}, Epoch: {Epoch}, SQLSTATE: {SqlState}",
                    groupName,
                    route.BucketId,
                    route.RoutingEpoch,
                    exception.SqlState);

                await RefreshMapAsync(map, cancellationToken);
            }
        }
    }

    private bool IsOutdated(ShardMap map)
    {
        return DateTimeOffset.UtcNow - map.LoadedAt > _maxMapAge;
    }

    private static ShardRoute ResolveRoute(
        ShardMap map,
        Guid entityId)
    {
        var bucketId = BucketResolver.Resolve(entityId);
        var route = map.Resolve(bucketId);

        if (route.IsFrozen)
        {
            throw new ShardRoutingException($"Bucket {bucketId} is frozen.");
        }

        if (route.ShardStatus is not ("active" or "draining"))
        {
            throw new ShardRoutingException($"Shard {route.ShardId} is unavailable.");
        }

        return route;
    }

    private async Task RefreshMapAsync(
        ShardMap observedMap,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await _mapProvider.RefreshIfCurrentAsync(observedMap, timeout.Token).WaitAsync(timeout.Token);
        }
        catch (Exception exception)
            when (exception is NpgsqlException
                      or TimeoutException
                      or InvalidOperationException ||
                  exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new ShardRoutingException($"Failed to refresh shard map '{observedMap.GroupName}'.", exception);
        }
    }

    private static bool IsRoutingError(PostgresException exception)
    {
        return exception.SqlState is
            "PZ001" or
            "PZ002" or
            "PZ003";
    }

    private static async Task InitializeTransactionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        ShardRoute route,
        CancellationToken cancellationToken)
    {
        const string sql = """
                           SELECT
                               set_config(
                                   'lifeops.bucket_id',
                                   CAST(@bucket_id AS TEXT),
                                   TRUE
                               ),
                               set_config(
                                   'lifeops.routing_epoch',
                                   CAST(@routing_epoch AS TEXT),
                                   TRUE
                               ),
                               public.assert_bucket_ownership(
                                   @bucket_id,
                                   @routing_epoch
                               );
                           """;

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("bucket_id", route.BucketId);
        command.Parameters.AddWithValue("routing_epoch", route.RoutingEpoch);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
