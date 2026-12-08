# AuthService

ASP.NET Core service currently integrating shared backend infrastructure. Registration, JWT issuance/verification, refresh-token rotation and session revocation are the next functional milestone; no complete authentication API is documented yet.

From `back/` after starting and migrating infrastructure:

```bash
dotnet run --project services/AuthService/AuthService.csproj
```

Use the logged listening address; Swagger UI is available in Development at `/swagger`. The service registers platform, directory, events and named identity-shard providers, Redis, GeoIP, logging and error catalog. HTTP middleware establishes proxy trust and localization/error behavior.

See [backend setup](../../README.md), [shared modules](../../docs/shared-modules.md), [error handling](../../docs/error-handling.md) and [sharding](../../docs/sharding.md).
