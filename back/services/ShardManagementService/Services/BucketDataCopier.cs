using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Infrastructure.PostgreSQL;

namespace ShardManagementService.Services;

public sealed class BucketDataCopier(IServiceProvider services)
{
    public async Task CopyAsync(long migrationId)
    {
        await using var platform = await OpenAsync("platform_db");
        await using var platformTx = await platform.BeginTransactionAsync();

        var migration = await LoadAsync(
            platform, platformTx, migrationId);

        if (migration.Status == "verifying") return;
        if (migration.Status != "copying") throw new InvalidOperationException("Invalid migration state.");

        var nextEpoch = checked(migration.RoutingEpoch + 1);

        await using var source = await OpenAsync(migration.SourceKey);
        await using var target = await OpenAsync(migration.TargetKey);

        await using var sourceTx = await source.BeginTransactionAsync();
        await using var targetTx = await target.BeginTransactionAsync();

        await ValidateOwnershipAsync(
            source, sourceTx,
            migration.BucketId, migration.RoutingEpoch,
            "frozen", false);

        await ValidateOwnershipAsync(
            target, targetTx,
            migration.BucketId, nextEpoch,
            "staging", true);

        // Identical serialization settings
        const string settingsSql = """
                                   SET LOCAL TIME ZONE 'UTC';
                                   SET LOCAL DateStyle TO 'ISO, YMD';
                                   SET LOCAL bytea_output TO 'hex';
                                   """;

        await using (var command = new NpgsqlCommand(settingsSql, source, sourceTx))
            await command.ExecuteNonQueryAsync();

        await using (var command = new NpgsqlCommand(settingsSql, target, targetTx))
            await command.ExecuteNonQueryAsync();

        // Target transaction context
        const string contextSql = """
                                  SELECT
                                      set_config('lifeops.bucket_id',
                                          CAST(@bucket_id AS TEXT), TRUE),
                                      set_config('lifeops.routing_epoch',
                                          CAST(@routing_epoch AS TEXT), TRUE);
                                  """;

        await using (var command = new NpgsqlCommand(contextSql, target, targetTx))
        {
            command.Parameters.AddWithValue("bucket_id", migration.BucketId);
            command.Parameters.AddWithValue("routing_epoch", nextEpoch);
            await command.ExecuteNonQueryAsync();
        }

        // USERS
        await CopyTableAsync(
            source, target, targetTx,
            migration.BucketId,
            "users",
            """
            user_id, public_id, username, name,
            phone_enc, img, is_admin, is_blocked,
            created_at, updated_at
            """,
            "user_id");

        // RECOVERY KEYS
        await CopyTableAsync(
            source, target, targetTx,
            migration.BucketId,
            "user_recovery_keys",
            """
            user_id, salt, encrypted_master_key,
            nonce, tag, created_at
            """,
            "user_id");

        // SESSIONS
        await CopyTableAsync(
            source, target, targetTx,
            migration.BucketId,
            "user_sessions",
            """
            id, device_id, user_id, public_key, auth_key_thumbprint,
            refresh_token_hash, ip_address,
            language, provider, app_version,
            device_name, platform, is_verified,
            last_active_at, token_rotated_at,
            expires_at, revoked_at, created_at
            """,
            "id");

        await targetTx.CommitAsync();
        await sourceTx.CommitAsync();

        // Update migration status
        const string completeSql = """
                                   UPDATE shard_migrations
                                   SET status = 'verifying',
                                       updated_at = NOW(),
                                       last_error = NULL
                                   WHERE id = @migration_id
                                     AND status = 'copying';
                                   """;

        await using (var command = new NpgsqlCommand(completeSql, platform, platformTx))
        {
            command.Parameters.AddWithValue("migration_id", migrationId);
            if (await command.ExecuteNonQueryAsync() != 1)
                throw new InvalidOperationException("Unexpected migration state.");
        }

        await platformTx.CommitAsync();
    }

    private static async Task CopyTableAsync(
        NpgsqlConnection source,
        NpgsqlConnection target,
        NpgsqlTransaction targetTx,
        short bucketId,
        string table,
        string columns,
        string orderBy)
    {
        var exportSql = $"""
                         COPY (
                             SELECT {columns}
                             FROM public.{table}
                             WHERE bucket_id = {bucketId}
                             ORDER BY {orderBy}
                         ) TO STDOUT WITH (FORMAT TEXT);
                         """;

        var importSql = $"""
                         COPY public.{table} ({columns})
                         FROM STDIN WITH (FORMAT TEXT);
                         """;

        var existsSql = $"""
                         SELECT EXISTS (
                             SELECT 1
                             FROM public.{table}
                             WHERE bucket_id = @bucket_id
                         );
                         """;

        await using var existsCommand = new NpgsqlCommand(existsSql, target, targetTx);

        existsCommand.Parameters.AddWithValue("bucket_id", bucketId);

        var alreadyExists = (bool)(await existsCommand.ExecuteScalarAsync())!;

        // Copy only if the target has no rows for this bucket.
        if (!alreadyExists)
        {
            await using var reader = await source.BeginTextExportAsync(exportSql);
            await using var writer = await target.BeginTextImportAsync(importSql);

            var buffer = new char[64 * 1024];
            int count;

            while ((count = await reader.ReadAsync(buffer.AsMemory())) > 0)
                await writer.WriteAsync(buffer.AsMemory(0, count));
        }

        // Compare all copied rows.
        await using var sourceReader = await source.BeginTextExportAsync(exportSql);
        await using var targetReader = await target.BeginTextExportAsync(exportSql);

        long rows = 0;

        while (true)
        {
            var sourceRow = await sourceReader.ReadLineAsync();
            var targetRow = await targetReader.ReadLineAsync();

            if (!string.Equals(sourceRow, targetRow, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Data mismatch in {table}.");
            }

            if (sourceRow is null) break;

            rows++;
        }

        Console.WriteLine($"{table}: {rows} rows verified.");
    }

    private static async Task ValidateOwnershipAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        short bucketId,
        long epoch,
        string status,
        bool exclusive)
    {
        var lockClause = exclusive ? "UPDATE" : "SHARE";

        var sql = $"""
                   SELECT 1
                   FROM public.bucket_ownership
                   WHERE bucket_id = @bucket_id
                     AND routing_epoch = @routing_epoch
                     AND status = @status
                   FOR {lockClause};
                   """;

        await using var command = new NpgsqlCommand(sql, connection, transaction);

        command.Parameters.AddWithValue("bucket_id", bucketId);
        command.Parameters.AddWithValue("routing_epoch", epoch);
        command.Parameters.AddWithValue("status", status);

        if (await command.ExecuteScalarAsync() is null)
        {
            throw new InvalidOperationException($"Invalid ownership for bucket {bucketId}.");
        }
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
                             AND b.is_frozen = TRUE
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
            reader.GetInt16(0),
            reader.GetString(1),
            reader.GetInt64(2),
            reader.GetString(3),
            reader.GetString(4));
    }

    private sealed record Migration(
        short BucketId,
        string Status,
        long RoutingEpoch,
        string SourceKey,
        string TargetKey
    );
}