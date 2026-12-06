using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Infrastructure.PostgreSQL;

namespace ShardManagementService.Services;

public sealed class BucketMigrationCutover(IServiceProvider services)
{
    public async Task CutoverAsync(long migrationId)
    {
        await using var platform = await OpenAsync("platform_db");

        // Persist cutover state
        const string startSql = """
                                UPDATE shard_migrations
                                SET status = 'cutover',
                                    updated_at = NOW()
                                WHERE id = @migration_id
                                  AND status = 'verifying';
                                """;

        await using (var command = new NpgsqlCommand(startSql, platform))
        {
            command.Parameters.AddWithValue("migration_id", migrationId);
            await command.ExecuteNonQueryAsync();
        }

        await using var platformTx = await platform.BeginTransactionAsync();

        var migration = await LoadAsync(platform, platformTx, migrationId);

        if (migration.Status is "cleanup" or "completed") return;

        if (migration.Status != "cutover" || !migration.IsFrozen ||
            migration.CurrentShardId != migration.SourceShardId)
        {
            throw new InvalidOperationException("Invalid cutover state.");
        }

        var nextEpoch = checked(migration.RoutingEpoch + 1);

        await using var source = await OpenAsync(migration.SourceKey);
        await using var target = await OpenAsync(migration.TargetKey);

        await using var sourceTx = await source.BeginTransactionAsync();

        // Verify and lock source ownership
        const string sourceSql = """
                                 SELECT 1
                                 FROM bucket_ownership
                                 WHERE bucket_id = @bucket_id
                                   AND routing_epoch = @routing_epoch
                                   AND status = 'frozen'
                                 FOR SHARE;
                                 """;

        await using (var command = new NpgsqlCommand(sourceSql, source, sourceTx))
        {
            command.Parameters.AddWithValue("bucket_id", migration.BucketId);
            command.Parameters.AddWithValue("routing_epoch", migration.RoutingEpoch);

            if (await command.ExecuteScalarAsync() is null)
                throw new InvalidOperationException("Source bucket is not frozen.");
        }

        // Activate target ownership
        const string activateSql = """
                                   UPDATE bucket_ownership
                                   SET status = 'active',
                                       updated_at = NOW()
                                   WHERE bucket_id = @bucket_id
                                     AND routing_epoch = @routing_epoch
                                     AND status IN ('staging', 'active');
                                   """;

        await ExecuteAsync(
            target, null, activateSql,
            ("bucket_id", migration.BucketId),
            ("routing_epoch", nextEpoch));

        // Switch global routing atomically
        const string switchSql = """
                                 WITH activated AS (
                                     UPDATE shards
                                     SET status = 'active',
                                         updated_at = NOW()
                                     WHERE id = @target_shard_id
                                       AND shard_group_id = @group_id
                                       AND status IN ('provisioning', 'active')
                                     RETURNING id
                                 ),
                                 switched AS (
                                     UPDATE shard_buckets b
                                     SET shard_id = activated.id,
                                         routing_epoch = @next_epoch,
                                         is_frozen = FALSE,
                                         updated_at = NOW()
                                     FROM activated
                                     WHERE b.shard_group_id = @group_id
                                       AND b.bucket_id = @bucket_id
                                       AND b.shard_id = @source_shard_id
                                       AND b.routing_epoch = @current_epoch
                                       AND b.is_frozen = TRUE
                                     RETURNING b.shard_group_id
                                 ),
                                 bumped AS (
                                     UPDATE shard_groups g
                                     SET routing_version = routing_version + 1,
                                         updated_at = NOW()
                                     FROM switched s
                                     WHERE g.id = s.shard_group_id
                                     RETURNING g.id
                                 )
                                 UPDATE shard_migrations m
                                 SET status = 'cleanup',
                                     updated_at = NOW(),
                                     last_error = NULL
                                 FROM bumped
                                 WHERE m.id = @migration_id
                                   AND m.shard_group_id = bumped.id
                                   AND m.status = 'cutover';
                                 """;

        await ExecuteAsync(
            platform, platformTx, switchSql,
            ("migration_id", migrationId),
            ("group_id", migration.GroupId),
            ("bucket_id", migration.BucketId),
            ("source_shard_id", migration.SourceShardId),
            ("target_shard_id", migration.TargetShardId),
            ("current_epoch", migration.RoutingEpoch),
            ("next_epoch", nextEpoch));

        await platformTx.CommitAsync();
        await sourceTx.CommitAsync();
    }

    private async ValueTask<NpgsqlConnection> OpenAsync(string key)
    {
        return await services
            .GetRequiredKeyedService<IPostgresConnectionProvider>(key)
            .OpenPrimaryConnectionAsync();
    }

    private static async Task<Migration> LoadAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long migrationId)
    {
        const string sql = """
                           SELECT
                               m.shard_group_id,
                               m.bucket_id,
                               m.status,
                               b.routing_epoch,
                               b.is_frozen,
                               b.shard_id,
                               m.source_shard_id,
                               m.target_shard_id,
                               src.connection_key,
                               dst.connection_key
                           FROM shard_migrations m
                           JOIN shard_buckets b
                               ON b.shard_group_id = m.shard_group_id
                               AND b.bucket_id = m.bucket_id
                           JOIN shards src ON src.id = m.source_shard_id
                           JOIN shards dst ON dst.id = m.target_shard_id
                           JOIN shard_groups g ON g.id = m.shard_group_id
                           WHERE m.id = @migration_id
                             AND g.name = 'identity'
                           FOR UPDATE OF m, b;
                           """;

        await using var command = new NpgsqlCommand(sql, connection, transaction);

        command.Parameters.AddWithValue("migration_id", migrationId);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync()) throw new InvalidOperationException("Migration not found.");

        return new Migration(
            reader.GetInt64(0),
            reader.GetInt16(1),
            reader.GetString(2),
            reader.GetInt64(3),
            reader.GetBoolean(4),
            reader.GetInt64(5),
            reader.GetInt64(6),
            reader.GetInt64(7),
            reader.GetString(8),
            reader.GetString(9));
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);

        foreach (var parameter in parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        if (await command.ExecuteNonQueryAsync() != 1)
            throw new InvalidOperationException("Unexpected migration state.");
    }

    private sealed record Migration(
        long GroupId,
        short BucketId,
        string Status,
        long RoutingEpoch,
        bool IsFrozen,
        long CurrentShardId,
        long SourceShardId,
        long TargetShardId,
        string SourceKey,
        string TargetKey);
}