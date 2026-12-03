-- INITIAL IDENTITY SHARD TOPOLOGY

WITH new_group AS (
    INSERT INTO shard_groups (name)
    VALUES ('identity')
    ON CONFLICT (name) DO NOTHING RETURNING id), 
new_shard AS (
    INSERT INTO shards (
        shard_group_id,
        name,
        connection_key,
        status
    )
    SELECT
        id,
        'identity-a',
        'identity_shard_a',
        'active'
    FROM new_group RETURNING id, shard_group_id 
)
INSERT INTO shard_buckets (
    shard_group_id,
    bucket_id,
    shard_id
)
SELECT
    s.shard_group_id,
    bucket,
    s.id
FROM new_shard s 
CROSS JOIN generate_series(0, 1023) AS bucket;
