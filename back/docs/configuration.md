# Backend configuration

`EnvLoader.Load()` uses DotNetEnv with `NoClobber()` and `TraversePath()` in the inspected archive: existing process settings take precedence and `.env` can be found above the working directory. Load it before building the host. Do not ship a real `.env` or use development credentials in production.

## Core settings

| Setting | Purpose |
| --- | --- |
| `POSTGRES_USER`, `POSTGRES_PASSWORD` | Administrative initialization / migration credentials |
| `DATABASES` | Comma-separated databases initialized/migrated on the main instance |
| `DB_USER`, `DB_PASSWORD` | Application role credentials in the later configuration |
| `SHARD_MANAGER_PASSWORD` | Separate shard management credential |
| `DB_HOST`, `DB_PORT` | Default database endpoint settings |
| `IDENTITY_SHARDS` | Comma-separated connection keys registered for identity shards |
| `REDIS_HOST`, `REDIS_PORT`, `REDIS_DB`, `REDIS_PASSWORD` | Redis endpoint and database |
| `TRUSTED_PROXIES`, `FORWARDED_LIMIT` | Exact proxy addresses and allowed hop count |
| `GEOIP_COUNTRY_DB_PATH`, `GEOIP_ANONYMOUS_DB_PATH` | Local database paths; anonymous DB optional |
| `GEOIP_LOAD_IN_MEMORY` | Load GeoIP reader in memory mode |
| `INSTANCE_ID` | Optional per-instance logging identifier |
| `COMPOSE_FILE` | Selected local Compose files |

Database named options support endpoint and tuning overrides. In later changes the connection key is separate from the logical database name; check `ConfigurationExtensions.cs` for exact override precedence, because the archived version predates that change. Never fall back to superuser credentials for the application in production.

Example for host-run services (illustrative, not a complete `.env`):

```dotenv
DATABASES=platform_db,identity_directory_db,identity_db,events_db
DB_USER=lifeops_auth
DB_HOST=localhost
DB_PORT=5432
IDENTITY_SHARDS=identity_shard_a,identity_shard_b,identity_shard_c
IDENTITY_SHARD_A_HOST=localhost
IDENTITY_SHARD_A_PORT=5432
IDENTITY_SHARD_B_HOST=localhost
IDENTITY_SHARD_B_PORT=5433
IDENTITY_SHARD_C_HOST=localhost
IDENTITY_SHARD_C_PORT=5434
REDIS_HOST=localhost
REDIS_PORT=6379
REDIS_DB=0
TRUSTED_PROXIES=
FORWARDED_LIMIT=1
GEOIP_COUNTRY_DB_PATH=infra/geoip/GeoLite2-Country.mmdb
GEOIP_ANONYMOUS_DB_PATH=
GEOIP_LOAD_IN_MEMORY=true
```

Populate required secrets and object-storage settings from the current `.env.example`. The host/port examples assume the corresponding development ports are published; inside containers, use service DNS names and container ports instead. Check the current Compose files.

## Database pool tuning

Inspected defaults: min pool 0, max pool 20, connection timeout 5s, command timeout 30s, idle lifetime 300s, connection lifetime 3600s, host load balancing enabled, host recheck 10s. Settings use `DB_MIN_POOL_SIZE`, `DB_MAX_POOL_SIZE`, `DB_CONNECTION_TIMEOUT`, `DB_COMMAND_TIMEOUT`, `DB_CONNECTION_IDLE_LIFETIME`, `DB_CONNECTION_LIFETIME`, `DB_LOAD_BALANCE_HOSTS`, `DB_HOST_RECHECK_SECONDS` and named overrides. These are not recommended universal production values; budget connections across every service instance and physical shard.

## Instance identity

Local fallback is machine name plus process ID. A Kubernetes Deployment can supply `INSTANCE_ID` via `valueFrom.fieldRef.fieldPath: metadata.uid`. See [deployment direction](../../docs/deployment.md).
