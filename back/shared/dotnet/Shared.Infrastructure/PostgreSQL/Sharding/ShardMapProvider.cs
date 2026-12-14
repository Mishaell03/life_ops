using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

internal sealed class ShardMapProvider : IShardMapProvider, IAsyncDisposable
{
    private readonly IPostgresConnectionProvider _postgres;
    private readonly ILogger<ShardMapProvider> _logger;
    private readonly string[] _groupNames;

    private readonly object _refreshSync = new();
    private readonly CancellationTokenSource _shutdown;

    private FrozenDictionary<string, ShardMap>? _maps;

    private Task? _refreshTask;
    private bool _disposed;

    public ShardMapProvider(
        IPostgresConnectionProvider postgres,
        ILogger<ShardMapProvider> logger,
        string[] groupNames,
        IHostApplicationLifetime lifetime)
    {
        _postgres = postgres;
        _logger = logger;

        _groupNames = groupNames
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (_groupNames.Length == 0 ||
            _groupNames.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException(
                "Valid shard groups are required.",
                nameof(groupNames));
        }

        _shutdown = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
    }

    public ShardMap GetMap(string groupName)
    {
        var maps = Volatile.Read(ref _maps) ??
                   throw new InvalidOperationException("Shard maps have not been initialized.");

        if (!maps.TryGetValue(groupName, out var map))
        {
            throw new InvalidOperationException($"Shard group '{groupName}' is not registered.");
        }

        return map;
    }

    public Task RefreshAsync(
        CancellationToken cancellationToken = default)
    {
        return WaitForRefreshAsync(null, cancellationToken);
    }

    public Task RefreshIfCurrentAsync(ShardMap observedMap, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(observedMap);

        return WaitForRefreshAsync(observedMap, cancellationToken);
    }

    private Task WaitForRefreshAsync(
        ShardMap? observedMap,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task sharedTask;

        lock (_refreshSync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (observedMap is not null && !ReferenceEquals(GetMap(observedMap.GroupName), observedMap))
            {
                return Task.CompletedTask;
            }

            if (_refreshTask is { IsCompleted: false } activeTask)
            {
                sharedTask = activeTask;
            }
            else
            {
                sharedTask = RefreshCoreAsync(_shutdown.Token);
                _refreshTask = sharedTask;

                // Observe errors even if every caller
                // cancels its wait.
                _ = sharedTask.ContinueWith(
                    static task => { _ = task.Exception; },
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted |
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }

        return sharedTask.WaitAsync(cancellationToken);
    }

    private async Task RefreshCoreAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var newMaps = await LoadMapsAsync(timeout.Token);
        var currentMaps = Volatile.Read(ref _maps);

        foreach (var (groupName, newMap) in newMaps)
        {
            if (currentMaps is null ||
                !currentMaps.TryGetValue(groupName, out var currentMap))
            {
                continue;
            }

            if (newMap.RoutingVersion < currentMap.RoutingVersion)
            {
                throw new InvalidOperationException($"Routing version regression for '{groupName}'.");
            }

            if (newMap.RoutingVersion == currentMap.RoutingVersion && !newMap.Routes.SequenceEqual(currentMap.Routes))
            {
                throw new InvalidOperationException($"Shard map '{groupName}' changed without a version increment.");
            }
        }

        Volatile.Write(ref _maps, newMaps);

        foreach (var (groupName, map) in newMaps)
        {
            if (currentMaps is null || !currentMaps.TryGetValue(groupName, out var previousMap) ||
                previousMap.RoutingVersion != map.RoutingVersion)
            {
                _logger.LogInformation(
                    "Shard map {GroupName} loaded. Version: {Version}, Buckets: {BucketCount}",
                    groupName,
                    map.RoutingVersion,
                    map.Routes.Length);
            }
        }
    }

    private async Task<FrozenDictionary<string, ShardMap>> LoadMapsAsync(
        CancellationToken cancellationToken)
    {
        const string sql = """
                           SELECT
                               sg.name,
                               sg.bucket_count,
                               sg.hash_algorithm,
                               sg.routing_version,
                               sb.bucket_id,
                               sb.routing_epoch,
                               sb.is_frozen,
                               s.id,
                               s.connection_key,
                               s.status
                           FROM shard_groups sg
                           JOIN shard_buckets sb
                               ON sb.shard_group_id = sg.id
                           JOIN shards s
                               ON s.id = sb.shard_id
                               AND s.shard_group_id = sg.id
                           WHERE sg.name = ANY(@groups)
                           ORDER BY sg.name, sb.bucket_id;
                           """;

        await using var connection = await _postgres.OpenPrimaryConnectionAsync(cancellationToken);

        await using var command = new NpgsqlCommand(sql, connection);

        command.Parameters.AddWithValue(
            "groups",
            NpgsqlDbType.Array | NpgsqlDbType.Text,
            _groupNames);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var groups = new Dictionary<string, (long Version, List<ShardRoute> Routes)>(StringComparer.Ordinal);

        while (await reader.ReadAsync(cancellationToken))
        {
            var groupName = reader.GetString(0);
            var bucketCount = reader.GetInt32(1);
            var hashAlgorithm = reader.GetString(2);
            var routingVersion = reader.GetInt64(3);

            if (bucketCount != BucketResolver.BucketCount ||
                hashAlgorithm != BucketResolver.HashAlgorithm)
            {
                throw new InvalidOperationException($"Unsupported shard configuration for '{groupName}'.");
            }

            var route = new ShardRoute(
                BucketId: reader.GetInt16(4),
                RoutingEpoch: reader.GetInt64(5),
                IsFrozen: reader.GetBoolean(6),
                ShardId: reader.GetInt64(7),
                ConnectionKey: reader.GetString(8),
                ShardStatus: reader.GetString(9)
            );

            if (route.ShardStatus is not ("active" or "draining"))
            {
                throw new InvalidOperationException($"Bucket {route.BucketId} belongs to an unavailable shard.");
            }

            if (string.IsNullOrWhiteSpace(route.ConnectionKey))
            {
                throw new InvalidOperationException($"Connection key is missing for shard {route.ShardId}.");
            }

            if (!groups.TryGetValue(groupName, out var group))
            {
                group = (routingVersion, new List<ShardRoute>());
                groups.Add(groupName, group);
            }

            group.Routes.Add(route);
        }

        var maps = new Dictionary<string, ShardMap>(StringComparer.Ordinal);

        var loadedAt = DateTimeOffset.UtcNow;

        foreach (var groupName in _groupNames)
        {
            if (!groups.TryGetValue(groupName, out var group))
            {
                throw new InvalidOperationException($"Shard group '{groupName}' was not found or has no buckets.");
            }

            if (group.Routes.Count != BucketResolver.BucketCount)
            {
                throw new InvalidOperationException($"Incomplete bucket map for '{groupName}'.");
            }

            for (var i = 0; i < group.Routes.Count; i++)
            {
                if (group.Routes[i].BucketId != i)
                {
                    throw new InvalidOperationException($"Invalid bucket sequence for '{groupName}'.");
                }
            }

            maps.Add(groupName, new ShardMap(
                GroupName: groupName,
                RoutingVersion: group.Version,
                LoadedAt: loadedAt,
                Routes: group.Routes.ToImmutableArray()
            ));
        }

        return maps.ToFrozenDictionary(
            StringComparer.Ordinal);
    }

    public async ValueTask DisposeAsync()
    {
        Task? refreshTask;

        lock (_refreshSync)
        {
            if (_disposed) return;
            _disposed = true;
            refreshTask = _refreshTask;
        }

        try
        {
            await _shutdown.CancelAsync();
            if (refreshTask is not null)
            {
                try
                {
                    await refreshTask;
                }
                catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
                {
                    _logger.LogDebug("Shard map refresh cancelled during shutdown.");
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Shard map refresh failed during shutdown.");
                }
            }
        }
        finally
        {
            _shutdown.Dispose();
        }
    }
}
