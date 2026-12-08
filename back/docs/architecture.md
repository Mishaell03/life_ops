# Backend architecture

## Shared library boundaries

```mermaid
flowchart TD
    Auth[AuthService] --> Web[Shared.Web]
    Auth --> Infra[Shared.Infrastructure]
    Auth --> Config[Shared.Configuration]
    Web --> Infra
    Infra --> Config
    Manager[ShardManagementService] --> Infra
    Manager --> Config
    Infra --> PG[(PostgreSQL)]
    Infra --> Redis[(Redis)]
    Infra --> MMDB[Local MMDB files]
```

`Shared.Configuration` loads environment-backed options and validates required settings. `Shared.Infrastructure` owns connection providers, routing, GeoIP, database logging and error catalog access. `Shared.Web` contains HTTP-specific trust and error-handling logic. The shard management process does not need HTTP middleware.

## Request lifecycle

Forwarded headers must be processed before consuming client IP. Localization determines the public error language; after JWT integration it must have access to validated claims. Error-handling middleware surrounds downstream business logic. A request involving identity data obtains a current bucket route and runs against the correct primary inside a fenced transaction. Services explicitly log meaningful user events; unhandled HTTP exceptions are handled by the error middleware.

Expected application errors use stable catalog codes. Unhandled failures are translated into a generic response and correlated with a server-error record. Ordinary request data, credentials and keys should not be blindly persisted.

## Persistence access

Use named/keyed providers instead of constructing a connection for each request. Multiple services can reuse infrastructure code without sharing process memory. Each process owns its own data source pools, Redis multiplexer and GeoIP reader. Pool budgets therefore multiply across instances and shards.

See [shared modules](shared-modules.md), [sharding](sharding.md), [logging](logging.md) and [error handling](error-handling.md).
