using Shared.Infrastructure.PostgreSQL;

namespace ShardManagementService.Services;

public sealed class BucketMigrationPlanner(
    IPostgresConnectionProvider postgres)
{
    public async Task<long> PlanAsync(
        string groupName,
        short bucketId,
        string targetShardName,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
                           INSERT INTO shard_migrations (
                               shard_group_id,
                               bucket_id,
                               source_shard_id,
                               target_shard_id,
                               status
                           )
                           SELECT
                               sg.id,
                               sb.bucket_id,
                               sb.shard_id,
                               dst.id,
                               'planned'
                           FROM shard_groups sg
                           JOIN shard_buckets sb
                               ON sb.shard_group_id = sg.id
                           JOIN shards src
                               ON src.id = sb.shard_id
                               AND src.shard_group_id = sg.id
                           JOIN shards dst
                               ON dst.shard_group_id = sg.id
                           WHERE sg.name = @group_name
                               AND sb.bucket_id = @bucket_id
                               AND dst.name = @target_shard_name
                               AND src.status IN ('active', 'draining')
                               AND dst.status IN ('active', 'provisioning')
                               AND src.id <> dst.id
                               AND sb.is_frozen = FALSE
                           RETURNING id;
                           """;

        await using var connection = await postgres.OpenPrimaryConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql;

        command.Parameters.AddWithValue("group_name", groupName);
        command.Parameters.AddWithValue("bucket_id", bucketId);
        command.Parameters.AddWithValue("target_shard_name", targetShardName);

        var result = await command.ExecuteScalarAsync(cancellationToken);

        return result is long migrationId
            ? migrationId
            : throw new InvalidOperationException("Unable to plan bucket migration.");
    }
}