# LifeOps backend

The backend uses ASP.NET Core (.NET 10) shared libraries, PostgreSQL, Redis and Docker-based development infrastructure. AuthService implements the migrated users_service operations with UUID identity sharding, JWT/DPoP, Telegram/Yandex/QR authentication, provider linking, recovery maintenance and session/device/bootstrap lifecycle. See the [migration parity and client compatibility table](services/AuthService/README.md#python-to-c-migration-parity). Legacy Python sources remain for reference; the Telegram bot remains a separate working Python service.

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

## Telegram bot networking

Set the required `BOT_USE_PROXY=true`
or `BOT_USE_PROXY=false` in `back/.env`. The internal proxy endpoint is fixed at
`socks5://xray:10808`. Keep the existing `COMPOSE_FILE` selection unchanged.
For proxy mode, explicitly start Xray alongside the bot:

```bash
docker compose --profile bot config --quiet
docker compose --profile bot up -d --build xray bot_service
```

Compose selects `bot-${BOT_USE_PROXY:-true}`: `bot-true` is internal and
`bot-false` has internet access. No extra Compose files, Make targets or launcher
scripts are needed. Unrelated services, migrations and seeds can load configuration
without the bot mode. An unset/empty mode selects only the isolated network as a
Compose default; the bot still rejects it at startup.

For direct mode, start only the bot; its only dependency is Redis:

```bash
docker compose --profile bot up -d --build bot_service
```

Xray and its private file are not needed for this command. An existing Xray instance
may remain running unused. Unqualified `--profile bot up` selects Xray too.
When switching modes, stop the old bot first, then run `up` again:

```bash
docker compose --profile bot stop bot_service
# Proxy mode; omit xray in direct mode.
docker compose --profile bot up -d --build xray bot_service
```

Stopping first ensures a dependency startup failure cannot leave the previous
direct instance running. Proxy mode has no direct internet route and does not
share networks with PostgreSQL/MinIO. Redis retains its other service connections
and ACL; attaching its dedicated bot network can cause one brief restart.
Docker Engine 28+ is required only for the existing `isolated` bridge gateway
option, which prevents access to host-bound services. No newer Compose features
such as `!override` are required. No command above removes volumes or user data.

The real `infra/xray/config.json` is private, ignored by Git and mounted read-only;
do not print it or include it in bug reports. See [Xray setup](infra/xray/README.md)
and [bot documentation](services/bot_service/README.md).

## Documentation

See the [backend documentation index](docs/README.md) for database configuration, sharding, bucket migration, logging and error handling. System-wide documentation is in [the repository docs](../docs/README.md).

**Destructive commands:** `make db-fresh CONFIRM=yes` resets development database schemas and shard state; `make fresh CONFIRM=yes` also resets object storage. Never use these on a persistent environment or to recover an in-progress migration.
