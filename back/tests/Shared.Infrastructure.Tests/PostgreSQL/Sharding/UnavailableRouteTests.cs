using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Shared.Configuration.Options;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.PostgreSQL.Sharding;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;
using Shared.Infrastructure.PostgreSQL;

namespace Shared.Infrastructure.Tests.PostgreSQL.Sharding;

public sealed class UnavailableRouteTests
{
    [Fact]
    public async Task RealProviderSharesRefreshAndCallerCancellationDoesNotCancelOtherWaiters()
    {
        var source = new GatedSource();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostApplicationLifetime>(new Lifetime());
        services.AddKeyedSingleton<IPostgresConnectionProvider>("platform_db", source);
        services.AddPostgresSharding("identity");
        await using var provider = services.BuildServiceProvider();
        var maps = provider.GetRequiredService<IShardMapProvider>();
        using var caller = new CancellationTokenSource();
        var cancelled = maps.RefreshAsync(caller.Token);
        var others = Enumerable.Range(0, 16).Select(_ => maps.RefreshAsync()).ToArray();
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.All(others, t => Assert.False(t.IsCompleted));
        source.Release.SetResult();
        foreach (var task in others) await Assert.ThrowsAsync<TimeoutException>(() => task);
        Assert.Equal(1, source.Opens);
    }

    private sealed class GatedSource : IPostgresConnectionProvider
    {
        public int Opens;
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Opens);
            await Release.Task.WaitAsync(cancellationToken);
            throw new TimeoutException("Synthetic topology outage");
        }
        public ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(CancellationToken cancellationToken = default) => throw new Exception("Unsafe replica");
    }
    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task RefreshesUnavailableRouteOnceBeforeOpeningPrimary(bool frozen, bool recovered)
    {
        var map = new Map(frozen, recovered);
        var registry = new Registry();
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<ShardingOptions>(o => o.MaxMapAge = 3600);
        services.AddPostgresSharding("identity");
        services.AddSingleton<IShardMapProvider>(map);
        services.AddSingleton<IShardDataSourceRegistry>(registry);
        await using var provider = services.BuildServiceProvider();
        var router = provider.GetRequiredService<IShardRouter>();
        var operation = router.ExecuteInTransactionAsync<bool>("identity", Guid.NewGuid(), (_, _, _) => throw new Exception("Business must not start"));
        if (recovered) await Assert.ThrowsAsync<ReachedPrimary>(() => operation);
        else await Assert.ThrowsAsync<ShardRoutingException>(() => operation);
        Assert.Equal(1, map.Refreshes);
        Assert.Equal(recovered ? 1 : 0, registry.Opens);
    }

    private sealed class ReachedPrimary : Exception;
    private sealed class Registry : IShardDataSourceRegistry
    {
        public int Opens;
        public ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(string connectionKey, CancellationToken cancellationToken = default)
        {
            Assert.Equal("safe-primary", connectionKey);
            Opens++;
            return ValueTask.FromException<NpgsqlConnection>(new ReachedPrimary());
        }
        public ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(string connectionKey, CancellationToken cancellationToken = default) => throw new Exception("Unsafe replica");
    }
    private sealed class Map(bool frozen, bool recovered) : IShardMapProvider
    {
        private ShardMap _map = Create(frozen, frozen ? "active" : "offline", 1);
        public int Refreshes;
        public ShardMap GetMap(string groupName) => _map;
        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RefreshIfCurrentAsync(ShardMap observedMap, CancellationToken cancellationToken = default)
        {
            Refreshes++;
            if (recovered) _map = Create(false, "active", 2);
            return Task.CompletedTask;
        }
        private static ShardMap Create(bool frozen, string status, long epoch) => new("identity", epoch, DateTimeOffset.UtcNow,
            Enumerable.Range(0, 1024).Select(n => new ShardRoute((short)n, 1, "safe-primary", epoch, frozen, status)).ToImmutableArray());
    }
}
