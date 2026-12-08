# Backend deployment and maintenance

## Compose files

`compose.yaml` defines base infrastructure. `compose.override.yaml` supports local access; the later `compose.sharding.yaml` defines additional identity database instances. `compose.prod.yaml` is not a complete production setup. Always use the same file selection for start, bootstrap, migrations and diagnostics.

```bash
export COMPOSE_FILE=compose.yaml:compose.override.yaml:compose.sharding.yaml
docker compose config --services
docker compose up -d
make migrate
make seed
```

Alternatively pass the same `COMPOSE` command to Make explicitly. If using `sudo`, shell environment may be filtered; using `.env` for `COMPOSE_FILE` or passing `COMPOSE` on the command line avoids depending on environment preservation. Use the current project's actual Compose files.

## Role bootstrap

PostgreSQL runs `/docker-entrypoint-initdb.d` only when initializing an empty data directory. Existing volumes may lack newly introduced roles. The later Makefile adds `db-bootstrap` as a prerequisite of `migrate` and discovers `postgres-shard-*` services from the selected Compose configuration. The role script creates missing roles, supports upgrading the legacy manager `NOLOGIN` role and leaves existing login passwords unchanged.

All relevant database containers must have `DB_PASSWORD` and `SHARD_MANAGER_PASSWORD`. Recreating a container to apply configuration is distinct from deleting its named persistent volume. Verify volume mappings before recreating; do not remove orphan containers blindly or use `down -v` on data you need.

## Checks

```bash
docker compose ps
make db-bootstrap
make migrate
```

For every configured identity primary, verify the expected schema version and grants. On `events_db`:

```sql
SELECT has_table_privilege('lifeops_auth', 'public.user_event_logs', 'INSERT'),
       has_table_privilege('lifeops_auth', 'public.server_error_logs', 'INSERT');
```

A missing role during grants indicates bootstrap/Compose configuration needs repair, not that data must be erased. Missing `events_db/seeds` is expected when there are no seed files; the seed target should skip such directories. Check logs for errors; a successful migration of the main database does not establish that B/C were included.

## Production boundary

The local Makefile manages local Compose services only. For remote shards, provision roles and schema on each primary through deployment orchestration. Pin compatible image versions rather than relying on floating tags. Avoid development seeds on persistent systems. Plan maintenance and backups for versioned SQL changes and keep admin credentials separate from API runtime. See [system deployment](../../docs/deployment.md).
