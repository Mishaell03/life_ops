using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Infrastructure.PostgreSQL;

namespace ShardManagementService.Services;

public sealed class BucketMigrationExecutor(IServiceProvider services)
{
    private IPostgresConnectionProvider Platform =>
        services.GetRequiredKeyedService<IPostgresConnectionProvider>("platform_db");

    public async Task MigrateAsync(
        short bucketId,
        string targetShardName)
    {
        long? migrationId = null;

        // Find an existing unfinished migration
        await using (var connection = await Platform.OpenPrimaryConnectionAsync())
        {
            const string sql = """
                               SELECT
                                   src.name,
                                   b.is_frozen,
                                   m.id,
                                   dst.name
                               FROM shard_buckets b
                               JOIN shard_groups g
                                   ON g.id = b.shard_group_id
                               JOIN shards src
                                   ON src.id = b.shard_id
                               LEFT JOIN shard_migrations m
                                   ON m.shard_group_id = b.shard_group_id
                                   AND m.bucket_id = b.bucket_id
                                   AND m.status NOT IN ('completed', 'cancelled')
                               LEFT JOIN shards dst
                                   ON dst.id = m.target_shard_id
                               WHERE g.name = 'identity'
                                   AND b.bucket_id = @bucket_id;
                               """;

            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("bucket_id", bucketId);
            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync()) throw new InvalidOperationException("Bucket not found.");

            var currentShard = reader.GetString(0);
            var isFrozen = reader.GetBoolean(1);

            if (!reader.IsDBNull(2))
            {
                migrationId = reader.GetInt64(2);
                var existingTarget = reader.GetString(3);

                if (existingTarget != targetShardName)
                {
                    throw new InvalidOperationException(
                        $"Migration {migrationId} already targets " +
                        $"{existingTarget}.");
                }
            }
            else
            {
                if (isFrozen) throw new InvalidOperationException("Bucket is frozen without an active migration.");

                if (currentShard == targetShardName)
                {
                    Console.WriteLine($"Bucket {bucketId} is already on {targetShardName}.");
                    return;
                }
            }
        }

        // Create migration if necessary
        if (migrationId is null)
        {
            var planner = new BucketMigrationPlanner(Platform);

            migrationId = await planner.PlanAsync(
                "identity",
                bucketId,
                targetShardName);
        }

        await ResumeAsync(migrationId.Value);
    }

    public async Task ResumeAsync(long migrationId)
    {
        while (true)
        {
            var status = await GetStatusAsync(migrationId);

            Console.WriteLine($"Migration {migrationId}: {status}");

            switch (status)
            {
                case "planned":
                case "fencing":
                    await new BucketMigrationFencer(services).FenceAsync(migrationId);
                    break;

                case "copying":
                    await new BucketDataCopier(services).CopyAsync(migrationId);
                    break;

                case "verifying":
                case "cutover":
                    await new BucketMigrationCutover(services).CutoverAsync(migrationId);
                    break;

                case "cleanup":
                    await new BucketMigrationCleanup(services).CleanupAsync(migrationId);
                    break;

                case "completed":
                    Console.WriteLine($"Migration {migrationId} completed.");
                    return;

                case "cancelled":
                    throw new InvalidOperationException("Migration was cancelled.");

                default:
                    throw new InvalidOperationException($"Unknown migration status: {status}");
            }

            // Prevent an infinite loop if a stage made no progress
            var nextStatus = await GetStatusAsync(migrationId);

            if (nextStatus == status)
            {
                throw new InvalidOperationException(
                    $"Migration {migrationId} did not advance " +
                    $"from status {status}.");
            }
        }
    }

    private async Task<string> GetStatusAsync(long migrationId)
    {
        const string sql = """
                           SELECT m.status
                           FROM shard_migrations m
                           JOIN shard_groups g
                               ON g.id = m.shard_group_id
                           WHERE m.id = @migration_id
                               AND g.name = 'identity';
                           """;

        await using var connection = await Platform.OpenPrimaryConnectionAsync();

        await using var command = new NpgsqlCommand(sql, connection);

        command.Parameters.AddWithValue("migration_id", migrationId);

        return await command.ExecuteScalarAsync() as string ??
               throw new InvalidOperationException($"Migration {migrationId} not found.");
    }
}