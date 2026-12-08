# Identity sharding and routing

## Stable virtual bucket contract

The identity group contains exactly 1,024 virtual buckets, numbered 0–1023. A physical shard can own many buckets. Moving ownership of a bucket does not change any user's UUID or require changing the hash algorithm.

Contract: `sha256-uuid-n-v1`.

1. Render the UUID as 32 lowercase hexadecimal characters without separators (`Guid.ToString("N")`).
2. Hash its ASCII bytes with SHA-256.
3. Interpret the first four digest bytes as an unsigned big-endian integer.
4. Take modulo 1024.

```csharp
var hash = SHA256.HashData(Encoding.ASCII.GetBytes(entityId.ToString("N")));
var bucket = (short)(BinaryPrimitives.ReadUInt32BigEndian(hash) % 1024);
```

The SQL `resolve_bucket(uuid)` implementation uses bytes 2 and 3 of the digest (zero-based): the omitted high 16 bits are a multiple of 1024, so the results are equivalent. Do not hash the binary UUID representation or use process-dependent hash codes.

| UUID | Bucket |
| --- | ---: |
| `550e8400-e29b-41d4-a716-446655440000` | 432 |
| `019b0000-0000-7000-8000-000000000001` | 902 |
| `019b0000-0000-7000-8000-000000000002` | 599 |
| `019b0000-0000-7000-8000-000000000003` | 339 |

These fixtures appear in `BucketResolverTests`. Changing bucket count or hashing is a data-placement protocol change, not a routine scale-up operation. More physical shards can be used without increasing the number of buckets, subject to the granularity of this design.

## Topology and map

The platform database stores the authoritative mapping: `shard_groups` defines the hash contract and routing version; `shards` defines physical endpoints through `connection_key` and status; `shard_buckets` maps bucket IDs to shard IDs, with a routing epoch and freeze flag. `shard_migrations` tracks moves and permits only one nonterminal migration per bucket through a partial unique index.

| Field | Scope | Purpose |
| --- | --- | --- |
| `routing_version` | Entire group | Snapshot generation; increase when routing content changes |
| `routing_epoch` | Individual bucket | Ownership generation; increase on cutover |
| `is_frozen` | Individual bucket | Stop normal routing while data is moved |

The map provider reads platform primary data, validates hash contract, completeness, bucket sequence and shard availability, and publishes immutable snapshots. Refreshes are serialized; a regressing version or changed contents at the same version are rejected. The hosted refresher loads at startup and retains the last valid snapshot on refresh failure. The inspected earlier source refreshes every 10 seconds; later configurable freshness limits should be checked against the current branch.

## Transaction fencing

```mermaid
sequenceDiagram
    participant H as Request handler
    participant R as ShardRouter
    participant M as Shard map
    participant P as Identity primary
    H->>R: user UUID and operation
    R->>M: resolve bucket and route
    M-->>R: connection key, epoch, frozen flag
    R->>P: begin transaction
    R->>P: set local bucket and epoch
    R->>P: assert_bucket_ownership
    P-->>R: active owner verified and locked
    R->>P: perform operation
    R->>P: commit
```

The later implementation sets `lifeops.bucket_id` and `lifeops.routing_epoch` transaction-locally. `assert_bucket_ownership` locks the local ownership row `FOR SHARE` and verifies `active` state and matching epoch. Row triggers on users, recovery keys and sessions enforce placement for writes. The management process acquires a conflicting ownership lock to freeze or change state, so existing fenced operations must finish first. A stale router cannot write to a frozen/retired owner even if it still has an old cached map.

Normal operations must use the shared router; direct SQL reads do not automatically acquire this ownership lock. A retry is safe only before application work has started (for recognized routing/ownership failures); do not blindly retry arbitrary writes. The later router implementation has been discussed but is not present in the inspected archive; validate the exact retry policy in current source before deployment.

Ownership statuses: `active`, `frozen`, `staging`, `retired`. Physical shard statuses: `provisioning`, `active`, `draining`, `retired`. A physical shard's status is distinct from a single bucket's local ownership status.

See [bucket migration](bucket-migration.md) for the transfer protocol.
