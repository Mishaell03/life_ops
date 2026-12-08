# LifeOps backend

The backend uses ASP.NET Core (.NET 10) shared libraries, PostgreSQL, Redis and Docker-based development infrastructure. AuthService is currently the host used to integrate and test common infrastructure; authentication endpoints are the next milestone.

## Getting started

Prerequisites: .NET 10 SDK, Docker Engine/Desktop with Compose v2, GNU Make, Bash and access to a local GeoLite2 Country database if configured. Work from `back/`.

```bash
cp .env.example .env
```

Review and fill in the example with local credentials and endpoint settings. Do not overwrite an existing `.env`. See [configuration](docs/configuration.md).

For the three-shard development configuration, select the Compose files consistently (for example set `COMPOSE_FILE=compose.yaml:compose.override.yaml:compose.sharding.yaml` in `.env`). Then run:

```bash
docker compose up -d
make migrate
make seed
```

`migrate` must run role bootstrap before applying schema/permission scripts. Verify that migrations include each configured shard. `seed` is intended for initial local test data, not a production rollout or post-migration repair. Add B/C to topology with the management workflow before attempting to move data to them; the initial SQL topology seeds only A in the inspected snapshot.

```bash
dotnet run --project services/AuthService/AuthService.csproj
```

Use the listening address printed by ASP.NET Core. In Development, OpenAPI and Swagger UI are available (Swagger route `/swagger`). Do not assume the temporary `_dev` test endpoints still exist.

If Docker requires elevated permissions on your machine, use the appropriate local Docker access policy and apply the same Compose selection to Make. On Fedora, check bind-mount permissions and SELinux labeling if a mount is denied.

## Documentation

See the [backend documentation index](docs/README.md) for database configuration, sharding, bucket migration, logging and error handling. System-wide documentation is in [the repository docs](../docs/README.md).

**Destructive commands:** `make db-fresh CONFIRM=yes` resets development database schemas and shard state; `make fresh CONFIRM=yes` also resets object storage. Never use these on a persistent environment or to recover an in-progress migration.
