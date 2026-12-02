using Npgsql;

namespace Shared.Infrastructure.PostgreSQL;

internal sealed class PostgresConnectionProvider
    : IPostgresConnectionProvider
{
    private readonly NpgsqlMultiHostDataSource _dataSource;

    public PostgresConnectionProvider(NpgsqlMultiHostDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(
        CancellationToken cancellationToken = default)
    {
        return _dataSource.OpenConnectionAsync(
            TargetSessionAttributes.ReadWrite,
            cancellationToken);
    }

    public ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(
        CancellationToken cancellationToken = default)
    {
        return _dataSource.OpenConnectionAsync(
            TargetSessionAttributes.PreferStandby,
            cancellationToken);
    }
}