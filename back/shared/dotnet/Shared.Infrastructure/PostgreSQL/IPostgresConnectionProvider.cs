using Npgsql;

namespace Shared.Infrastructure.PostgreSQL;

public interface IPostgresConnectionProvider
{
    // только основная бд
    ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(CancellationToken cancellationToken = default);
    
    // основная бд или реплика, но реплика предпочтительнее
    ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(CancellationToken cancellationToken = default);
}