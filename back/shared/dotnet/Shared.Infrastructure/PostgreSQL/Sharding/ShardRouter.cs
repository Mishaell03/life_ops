using System.Data;
using Npgsql;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;
using Microsoft.Extensions.Options;
using Shared.Configuration.Options;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

internal sealed class ShardRouter : IShardRouter
{
    private readonly IShardMapProvider _mapProvider;
    private readonly IShardDataSourceRegistry _registry;
    private readonly TimeSpan _maxMapAge;
    
    public ShardRouter(
        IShardMapProvider mapProvider,
        IShardDataSourceRegistry registry,
        IOptions<ShardingOptions> options)
    {
        _mapProvider = mapProvider;
        _registry = registry;
        _maxMapAge = TimeSpan.FromSeconds(options.Value.MaxMapAge);
    }

    public ShardRoute Resolve(
        string groupName,
        Guid entityId)
    {
        var map = _mapProvider.GetMap(groupName);

        if (DateTimeOffset.UtcNow - map.LoadedAt > _maxMapAge)
        {
            throw new InvalidOperationException($"Shard map '{groupName}' is outdated.");
        }

        var bucketId = BucketResolver.Resolve(entityId);
        var route = map.Resolve(bucketId);

        if (route.IsFrozen)
        {
            throw new InvalidOperationException($"Bucket {bucketId} is frozen.");
        }

        if (route.ShardStatus is not ("active" or "draining"))
        {
            throw new InvalidOperationException($"Shard {route.ShardId} is unavailable.");
        }

        return route;
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        string groupName,
        Guid entityId,
        Func<NpgsqlConnection, NpgsqlTransaction,
        CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var route = Resolve(groupName, entityId);
        
        await using var connection = await _registry.OpenPrimaryConnectionAsync(route.ConnectionKey, cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        await InitializeTransactionAsync(
            connection,
            transaction,
            route,
            cancellationToken);

        var result = await operation(
            connection,
            transaction,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return result;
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
                                   'lifeops.routing_epoch',
                                   CAST(@routing_epoch AS TEXT),
                                   TRUE
                               ),
                               public.assert_bucket_ownership(
                                   @bucket_id,
                                   @routing_epoch
                               );
                           """;

        await using var command = new NpgsqlCommand(
            sql,
            connection,
            transaction);

        command.Parameters.AddWithValue("bucket_id", route.BucketId);
        command.Parameters.AddWithValue("routing_epoch", route.RoutingEpoch);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}