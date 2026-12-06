using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Infrastructure.PostgreSQL;

namespace ShardManagementService.Services;

public sealed class BucketMigrationFencer(IServiceProvider services)
{
    public async Task FenceAsync(long migrationId)
    {
        await using var platform = await OpenAsync("platform_db");
        // Freeze global routing
        await using (var transaction = await platform.BeginTransactionAsync())
        {
            var migration = await LoadAsync(platform, transaction, migrationId);
            if (migration.Status == "copying") return;
            if (migration.Status == "planned" && !migration.IsFrozen)
            {
                const string sql = """
                                   WITH frozen AS (
                                       UPDATE shard_buckets
                                       SET is_frozen = TRUE,
                                           updated_at = NOW()
                                       WHERE shard_group_id = @group_id
                                         AND bucket_id = @bucket_id
                                       RETURNING shard_group_id
                                   ),
                                   bumped AS (
                                       UPDATE shard_groups g
                                       SET routing_version = routing_version + 1,
                                           updated_at = NOW()
                                       FROM frozen f
                                       WHERE g.id = f.shard_group_id
                                       RETURNING g.id
                                   )
                                   UPDATE shard_migrations m
                                   SET status = 'fencing',
                                       started_at = COALESCE(started_at, NOW()),
                                       updated_at = NOW()
                                   FROM bumped
                                   WHERE m.id = @migration_id
                                     AND m.shard_group_id = bumped.id
                                     AND m.status = 'planned';
                                   """;

                await ExecuteAsync(
                    platform, transaction, sql,
                    ("group_id", migration.GroupId),
                    ("bucket_id", migration.BucketId),
                    ("migration_id", migrationId));
            }
            else if (migration.Status != "fencing" || !migration.IsFrozen)
            {
                throw new InvalidOperationException("Invalid migration state.");
            }

            await transaction.CommitAsync();
        }

        // Freeze source and prepare target
        await using (var transaction = await platform.BeginTransactionAsync())
        {
            var migration = await LoadAsync(platform, transaction, migrationId);

            if (migration.Status == "copying") return;
            if (migration.Status != "fencing" || !migration.IsFrozen)
                throw new InvalidOperationException("Invalid fencing state.");

            var nextEpoch = checked(migration.RoutingEpoch + 1);

            await using var source = await OpenAsync(migration.SourceKey);
            await using var target = await OpenAsync(migration.TargetKey);

            const string freezeSourceSql = """
                                           UPDATE bucket_ownership
                                           SET status = 'frozen',
                                               updated_at = NOW()
                                           WHERE bucket_id = @bucket_id
                                             AND routing_epoch = @routing_epoch
                                             AND status IN ('active', 'frozen');
                                           """;

            await ExecuteAsync(
                source, null, freezeSourceSql,
                ("bucket_id", migration.BucketId),
                ("routing_epoch", migration.RoutingEpoch));

            const string prepareTargetSql = """
                                            INSERT INTO bucket_ownership AS ownership (
                                                bucket_id,
                                                routing_epoch,
                                                status
                                            )
                                            VALUES (@bucket_id, @routing_epoch, 'staging')
                                            ON CONFLICT (bucket_id) DO UPDATE
                                            SET routing_epoch = EXCLUDED.routing_epoch,
                                                status = 'staging',
                                                updated_at = NOW()
                                            WHERE (
                                                ownership.status = 'retired'
                                                AND ownership.routing_epoch < EXCLUDED.routing_epoch
                                            ) OR (
                                                ownership.status = 'staging'
                                                AND ownership.routing_epoch = EXCLUDED.routing_epoch
                                            );
                                            """;

            await ExecuteAsync(
                target, null, prepareTargetSql,
                ("bucket_id", migration.BucketId),
                ("routing_epoch", nextEpoch));

            const string completeSql = """
                                       UPDATE shard_migrations
                                       SET status = 'copying',
                                           updated_at = NOW(),
                                           last_error = NULL
                                       WHERE id = @migration_id
                                         AND status = 'fencing';
                                       """;

            await ExecuteAsync(
                platform, transaction, completeSql,
                ("migration_id", migrationId));

            await transaction.CommitAsync();
        }
    }

    private async ValueTask<NpgsqlConnection> OpenAsync(string key)
    {
        return await services.GetRequiredKeyedService<IPostgresConnectionProvider>(key).OpenPrimaryConnectionAsync();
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
                             AND b.shard_id = m.source_shard_id
                             AND src.status IN ('active', 'draining')
                             AND dst.status IN ('active', 'provisioning')
                           FOR UPDATE OF m, b;
                           """;

        await using var command = new NpgsqlCommand(sql, connection, transaction);

        command.Parameters.AddWithValue("migration_id", migrationId);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            throw new InvalidOperationException("Migration not found or topology changed.");

        return new Migration(
            reader.GetInt64(0),
            reader.GetInt16(1),
            reader.GetString(2),
            reader.GetInt64(3),
            reader.GetBoolean(4),
            reader.GetString(5),
            reader.GetString(6));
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
        {
            throw new InvalidOperationException("Unexpected migration state.");
        }
    }

    private sealed record Migration(
        long GroupId,
        short BucketId,
        string Status,
        long RoutingEpoch,
        bool IsFrozen,
        string SourceKey,
        string TargetKey);
}