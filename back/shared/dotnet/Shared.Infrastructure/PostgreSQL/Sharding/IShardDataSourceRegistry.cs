using Npgsql;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

public interface IShardDataSourceRegistry
{
    ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(
        string connectionKey,
        CancellationToken cancellationToken = default);

    ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(
        string connectionKey,
        CancellationToken cancellationToken = default);
}