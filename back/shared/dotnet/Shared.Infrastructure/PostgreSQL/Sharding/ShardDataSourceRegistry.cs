using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

internal sealed class ShardDataSourceRegistry : IShardDataSourceRegistry
{
    private readonly IServiceProvider _services;

    public ShardDataSourceRegistry(IServiceProvider services)
    {
        _services = services;
    }

    private IPostgresConnectionProvider GetProvider(
        string connectionKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionKey);
        return _services.GetRequiredKeyedService<IPostgresConnectionProvider>(connectionKey);
    }

    public ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(
        string connectionKey,
        CancellationToken cancellationToken = default)
    {
        return GetProvider(connectionKey).OpenPrimaryConnectionAsync(cancellationToken);
    }

    public ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(
        string connectionKey,
        CancellationToken cancellationToken = default)
    {
        return GetProvider(connectionKey).OpenReplicaPreferredConnectionAsync(cancellationToken);
    }
}