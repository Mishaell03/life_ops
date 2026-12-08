# Backend documentation

| Document | Scope |
| --- | --- |
| [Architecture](architecture.md) | Modules, dependency boundaries and request lifecycle |
| [Databases](databases.md) | Domain schemas, permissions and lifecycle |
| [Sharding](sharding.md) | Hash contract, map, routing, ownership and fencing |
| [Bucket migration](bucket-migration.md) | State machine, commands, recovery and invariants |
| [Replication](replication.md) | Connection selection vs actual replication |
| [Configuration](configuration.md) | Environment and named connections |
| [Shared modules](shared-modules.md) | PostgreSQL, Redis, IP and GeoIP interfaces |
| [Logging](logging.md) | Database event logging and trace IDs |
| [Error handling](error-handling.md) | Localized error catalog and response contract |
| [Deployment](deployment.md) | Local infrastructure workflow and operational checks |
| [Development](development.md) | Change and test practices |

Service-specific entry points: [AuthService](../services/AuthService/README.md), [ShardManagementService](../services/ShardManagementService/README.md).

For the system architecture, network boundaries and roadmap, see [root documentation](../../docs/README.md).
