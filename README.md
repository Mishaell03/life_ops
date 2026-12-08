# LifeOps

LifeOps is an early-stage messaging platform and an engineering project focused on secure communication, distributed backend services and horizontal scaling.

The current milestone is the backend infrastructure. User registration, authentication, messaging and end-to-end encryption are not yet delivered as complete product features. This repository should not be used to protect real communications at this stage.

## Repository layout

| Path | Purpose |
| --- | --- |
| `docs/` | System-wide architecture, networking, security and roadmap |
| `back/` | Backend services, shared libraries and infrastructure |
| `back/docs/` | Backend implementation and operational documentation |
| Frontend directory | Client application; its documentation will be maintained alongside the client |

## Documentation

- [Documentation index](docs/README.md)
- [System architecture](docs/architecture.md)
- [Backend quick start](back/README.md)
- [Database architecture](back/docs/databases.md)
- [Sharding and routing](back/docs/sharding.md)
- [Bucket migration](back/docs/bucket-migration.md)
- [Roadmap and current limitations](docs/roadmap.md)
- [Contributing](CONTRIBUTING.md)
- [Security policy](SECURITY.md)

## Technology

The current backend direction uses C# and ASP.NET Core (.NET 10), PostgreSQL, Npgsql, Redis, Flyway, Docker Compose and S3-compatible object storage. Kubernetes, Kafka and broader production observability are planned, not prerequisites for the current local development environment.

## Status

Pre-alpha. Interfaces, database schemas and deployment conventions are subject to change. See the roadmap for the distinction between implemented mechanisms, manually exercised scenarios and future work.
