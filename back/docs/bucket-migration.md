# Bucket migration protocol

The migration moves one virtual bucket between physical identity databases. The intent is to keep unrelated buckets available while freezing operations for the bucket being moved. It is not a zero-downtime guarantee for that bucket, and it does not use a distributed atomic transaction across PostgreSQL instances.

## State machine

```mermaid
stateDiagram-v2
    [*] --> planned
    planned --> fencing
    fencing --> copying
    copying --> verifying
    verifying --> cutover
    cutover --> cleanup
    cleanup --> completed
    completed --> [*]
```

`cancelled` is a terminal state in the schema; this diagram omits cancellation because a safe cancellation workflow has not been demonstrated.

| State / action | Effect |
| --- | --- |
| Plan | Validate source, target and bucket; create one nonterminal migration |
| Fence | Freeze global route and increment group version; freeze old local owner; create target staging ownership at epoch + 1 |
| Copy and verify | Copy users, recovery keys and sessions in dependency order; compare source and destination while fenced |
| Cutover | Activate target at the next epoch, atomically publish new global route and version, transition to cleanup |
| Cleanup | Check route and target ownership; delete source children then users, mark old owner retired, finish migration |

Copy excludes generated bucket columns. Verification precedes publication; after cutover, the destination may accept legitimate new writes, so equality with the old copy is no longer a valid cleanup requirement. Cleanup must not modify destination data.

## Example: bucket 902

```mermaid
sequenceDiagram
    participant P as Platform primary
    participant A as Source A
    participant B as Target B
    P->>P: freeze route, version + 1
    P->>A: fence epoch 1
    P->>B: stage epoch 2
    A-->>B: copy and verify bucket rows
    P->>B: activate epoch 2
    P->>P: publish B, epoch 2, version + 1
    P->>A: verify then remove old copy
    P->>P: mark completed
```

Initially, all 1024 buckets are seeded onto A at epoch 1. Development reports confirmed the initial bucket 902 transfer and cleanup, and a later startup log showed a valid map at routing version 7. The complete B-to-C-to-A command transcript was not available for review. These observations are not proof of behavior under concurrent load.

## Commands

Run from `back/`, only after all participating physical shards are bootstrapped, migrated and configured in topology and connection settings. Example targets assume `identity-b` has already been registered. A new empty PostgreSQL instance is not automatically a valid migration target.

```bash
dotnet run --project services/ShardManagementService -- migrate 902 identity-b
# Continue an existing migration by its actual ID
dotnet run --project services/ShardManagementService -- resume 1
```

The stage commands used for diagnosis are `plan <bucket_id> <target_shard>`, `fence <migration_id>`, `copy <migration_id>`, `cutover <migration_id>` and `cleanup <migration_id>`. Do not skip stages or manually edit state to get past a failure. The executor reads the stored state and dispatches the next stage; use a single management executor until concurrent execution has been verified.

## Inspect state

On `platform_db`:

```sql
SELECT m.id, m.bucket_id, src.name AS source, dst.name AS target,
       m.status, m.started_at, m.finished_at, m.last_error
FROM shard_migrations m
JOIN shards src ON src.id = m.source_shard_id
JOIN shards dst ON dst.id = m.target_shard_id
ORDER BY m.id DESC;

SELECT g.name, b.bucket_id, s.name AS owner, b.routing_epoch,
       b.is_frozen, g.routing_version
FROM shard_buckets b
JOIN shard_groups g ON g.id = b.shard_group_id
JOIN shards s ON s.id = b.shard_id AND s.shard_group_id = b.shard_group_id
WHERE g.name = 'identity' AND b.bucket_id = 902;
```

On each physical `identity_db`:

```sql
SELECT bucket_id, routing_epoch, status
FROM bucket_ownership WHERE bucket_id = 902;
SELECT count(*) FROM users WHERE bucket_id = 902;
SELECT count(*) FROM user_recovery_keys WHERE bucket_id = 902;
SELECT count(*) FROM user_sessions WHERE bucket_id = 902;
```

After a completed move, global ownership points to the destination, the destination is active at the new epoch, and the old owner is retired with no remaining bucket rows. A finished migration has `finished_at` set. Counts on the active destination can subsequently change.

## Failure and resume model

| Failure window | Intended recovery behavior |
| --- | --- |
| Global freeze committed, local fencing incomplete | Resume fencing; validate existing ownership and continue |
| Copy transaction interrupted | Roll back incomplete target transaction; resume from persisted state |
| Target copy committed, platform state not advanced | Validate existing target rows rather than blindly duplicate them |
| Target activated, global publication failed | Resume cutover; old source remains fenced |
| Source cleanup committed, completion update failed | Validate retired empty source; mark migration completed |

The protocol relies on transactions within each database, ordering and repeatable stage operations. Exact crash recovery, timeout behavior, parallel migrations, failover and cancellation require further integration testing. A failed stage is not permission to delete the source; retain the data and inspect all ownership records. Never run reset or seed commands as a migration-recovery procedure.
