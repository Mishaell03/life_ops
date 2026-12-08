# ShardManagementService

Administrative command-line service for identity bucket migration. It operates with separate management credentials and must not be exposed as a public API. The service uses the same keyed database providers as the backend, but with management-role credentials.

From `back/`, with valid topology, roles and migrated target shards:

```bash
dotnet run --project services/ShardManagementService -- migrate 902 identity-b
dotnet run --project services/ShardManagementService -- resume 1
```

Use actual target names and migration IDs. Stage commands are `plan`, `fence`, `copy`, `cutover`, `cleanup`. Use one executor until concurrent execution has been verified. A new physical shard must be provisioned and registered before it can receive a bucket. Never reset schemas to recover an incomplete transfer.

Read [bucket migration](../../docs/bucket-migration.md) for invariants, verification queries and failure windows. [Sharding](../../docs/sharding.md) explains the routing contract.
