using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Infrastructure.PostgreSQL;

namespace ShardManagementService.Services;

public sealed class BucketMigrationCleanup(IServiceProvider services)
{
    public async Task CleanupAsync(long migrationId)
    {
        await using var platform = await OpenAsync("platform_db");
        await using var platformTx = await platform.BeginTransactionAsync();

        var migration = await LoadAsync(platform, platformTx, migrationId);
        if (migration.Status == "completed") return;

        if (migration.Status != "cleanup" || !migration.RouteSwitched)
        {
            throw new InvalidOperationException("Invalid cleanup state.");
        }

        var sourceEpoch = migration.RoutingEpoch - 1;

        await using var source = await OpenAsync(migration.SourceKey);
        await using var target = await OpenAsync(migration.TargetKey);

        await using var sourceTx = await source.BeginTransactionAsync();
        await using var targetTx = await target.BeginTransactionAsync();

        // Lock source ownership
        const string sourceSql = """
                                 SELECT status
                                 FROM public.bucket_ownership
                                 WHERE bucket_id = @bucket_id
                                   AND routing_epoch = @routing_epoch
                                 FOR UPDATE;
                                 """;

        var sourceStatus = await ScalarAsync(
            source, sourceTx, sourceSql,
            ("bucket_id", migration.BucketId),
            ("routing_epoch", sourceEpoch)) as string;

        if (sourceStatus is not ("frozen" or "retired"))
        {
            throw new InvalidOperationException("Invalid source ownership.");
        }

        // Verify target ownership
        const string targetSql = """
                                 SELECT 1
                                 FROM public.bucket_ownership
                                 WHERE bucket_id = @bucket_id
                                   AND routing_epoch = @routing_epoch
                                   AND status = 'active'
                                 FOR SHARE;
                                 """;

        if (await ScalarAsync(target, targetTx, targetSql,
                ("bucket_id", migration.BucketId),
                ("routing_epoch", migration.RoutingEpoch)) is null)
        {
            throw new InvalidOperationException(
                "Target bucket is not active.");
        }

        if (sourceStatus == "frozen")
        {
            // Initialize cleanup context
            const string contextSql = """
                                      SELECT
                                          set_config('lifeops.bucket_id',
                                              CAST(@bucket_id AS TEXT), TRUE),
                                          set_config('lifeops.routing_epoch',
                                              CAST(@routing_epoch AS TEXT), TRUE);
                                      """;

            await ScalarAsync(source, sourceTx, contextSql,
                ("bucket_id", migration.BucketId),
                ("routing_epoch", sourceEpoch));

            // Delete dependent rows first
            foreach (var table in new[]
                     {
                         "user_sessions",
                         "user_recovery_keys",
                         "users"
                     })
            {
                var deleted = await ExecuteAsync(source, sourceTx,
                    $"DELETE FROM public.{table} WHERE bucket_id = @bucket_id;",
                    ("bucket_id", migration.BucketId));

                Console.WriteLine($"{table}: {deleted} rows deleted.");
            }

            // Retire old ownership
            const string retireSql = """
                                     UPDATE public.bucket_ownership
                                     SET status = 'retired',
                                         updated_at = NOW()
                                     WHERE bucket_id = @bucket_id
                                       AND routing_epoch = @routing_epoch
                                       AND status = 'frozen';
                                     """;

            if (await ExecuteAsync(source, sourceTx, retireSql,
                    ("bucket_id", migration.BucketId),
                    ("routing_epoch", sourceEpoch)) != 1)
            {
                throw new InvalidOperationException("Unable to retire source bucket.");
            }
        }

        // Verify that source contains no remaining data
        const string verifySql = """
                                 SELECT
                                     EXISTS (
                                         SELECT 1 FROM public.users
                                         WHERE bucket_id = @bucket_id
                                     )
                                     OR EXISTS (
                                         SELECT 1 FROM public.user_sessions
                                         WHERE bucket_id = @bucket_id
                                     )
                                     OR EXISTS (
                                         SELECT 1 FROM public.user_recovery_keys
                                         WHERE bucket_id = @bucket_id
                                     );
                                 """;

        if (await ScalarAsync(source, sourceTx, verifySql,
                ("bucket_id", migration.BucketId)) is not false)
        {
            throw new InvalidOperationException("Source bucket still contains data.");
        }

        await sourceTx.CommitAsync();

        // Complete migration
        const string completeSql = """
                                   UPDATE shard_migrations
                                   SET status = 'completed',
                                       updated_at = NOW(),
                                       finished_at = NOW(),
                                       last_error = NULL
                                   WHERE id = @migration_id
                                     AND status = 'cleanup';
                                   """;

        if (await ExecuteAsync(platform, platformTx, completeSql,
                ("migration_id", migrationId)) != 1)
        {
            throw new InvalidOperationException("Unable to complete migration.");
        }

        await platformTx.CommitAsync();
        await targetTx.CommitAsync();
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
                               m.bucket_id,
                               m.status,
                               b.routing_epoch,
                               src.connection_key,
                               dst.connection_key,
                               (
                                   b.shard_id = m.target_shard_id
                                   AND b.is_frozen = FALSE
                                   AND dst.status = 'active'
                                   AND b.routing_epoch > 1
                               )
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

        if (!await reader.ReadAsync())
            throw new InvalidOperationException("Migration not found.");

        return new Migration(
            reader.GetInt16(0),
            reader.GetString(1),
            reader.GetInt64(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetBoolean(5));
    }

    private static async Task<object?> ScalarAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);

        foreach (var parameter in parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        return await command.ExecuteScalarAsync();
    }

    private static async Task<int> ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);

        foreach (var parameter in parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        return await command.ExecuteNonQueryAsync();
    }

    private sealed record Migration(
        short BucketId,
        string Status,
        long RoutingEpoch,
        string SourceKey,
        string TargetKey,
        bool RouteSwitched);
}