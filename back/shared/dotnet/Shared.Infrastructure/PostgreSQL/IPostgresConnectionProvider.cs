using Npgsql;

namespace Shared.Infrastructure.PostgreSQL;

public interface IPostgresConnectionProvider
{
    ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(CancellationToken cancellationToken = default);
    ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(CancellationToken cancellationToken = default);
}