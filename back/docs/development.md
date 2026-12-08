# Backend development

Use the existing .NET solution and shared projects rather than duplicating infrastructure in each service. Keep HTTP-specific components in `Shared.Web`, persistence-related components in `Shared.Infrastructure`, and option binding in `Shared.Configuration`.

## Build and tests

From `back/`:

```bash
dotnet build
dotnet test
```

If more than one solution/project is present, specify the current solution or project explicitly. The inspected archive contains `BucketResolverTests` under `tests/Shared.Infrastructure.Tests/PostgreSQL/Sharding/` covering reference vectors, range and determinism. The existence of those tests does not establish coverage of the migration state machine.

## Integration scenarios to preserve

- Fresh local bootstrap on all physical instances; repeat bootstrap on existing volumes.
- Routing contract agreement between SQL and C#; stale map rejection and frozen owner behavior.
- Transfer between A/B/C, including recovery keys and sessions, repeated cleanup and resume after each failure window.
- Redis ping, local GeoIP country, trusted/untrusted forwarded-header behavior.
- Event inserts with runtime role; localized 401 and generic 500 with matching database trace ID.
- Database outages, concurrent writes during fencing, concurrent executor attempts, replication lag and restore drills.

The last group is future verification work; do not report those scenarios as already passed. Remove temporary `_dev` test routes before merging; prefer repeatable integration tests instead.

## Schema and secrets

Pre-alpha development permits rewriting existing migrations when all affected local schemas can be reset. A reset destroys test data and routing history. On persistent systems, use new migrations. Keep real `.env`, secrets, MMDB binaries and build outputs outside source control. Avoid logging personal or sensitive request data. See [contribution guide](../../CONTRIBUTING.md) and [security](../../docs/security.md).
