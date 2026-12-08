# Replication and connection selection

Sharding distributes different data subsets. Replication maintains copies of the same PostgreSQL database. They address different problems and must not be conflated.

The shared provider in the inspected source creates a keyed `NpgsqlMultiHostDataSource`. `OpenPrimaryConnectionAsync` requests `TargetSessionAttributes.ReadWrite`; `OpenReplicaPreferredConnectionAsync` requests `PreferStandby` (standby preferred, primary fallback). This configures selection of existing database endpoints; it does not create replicas, elect a primary or ensure replication freshness.

A host list for one connection key must refer to instances belonging to the same logical shard/database and compatible replication topology. Never put independent shards A and B in the same multi-host pool. The router selects a shard first, then its provider selects an eligible host.

Use primary connections for fenced transactions, routing metadata, writes and reads that require current state. Replica reads may lag; their use must be explicit and compatible with the operation's consistency requirements.

Physical replication setup, failover orchestration, replication lag policies, promotion fencing and backups/restore tests remain future work. See [roadmap](../../docs/roadmap.md).
