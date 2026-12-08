# Shared backend modules

## Shared.Configuration

`EnvLoader`, `DatabaseOptions`, `RedisOptions` and configuration extensions provide reusable configuration registration. Database options are named by connection key in the later implementation. GeoIP options configure local paths and loading mode. Application configuration should be validated before handling traffic.

## Shared.Infrastructure

| Component | Role |
| --- | --- |
| `AddPostgres` / `IPostgresConnectionProvider` | Keyed pooled PostgreSQL connections |
| `BucketResolver`, `ShardMapProvider`, `ShardRouter` | Identity placement and fenced routing |
| `AddRedis` | Singleton `IConnectionMultiplexer` and logical `IDatabase` |
| `IGeoIpService` | Local country and optional anonymous-IP lookup |
| `IEventLogger` | User events and internal errors in `events_db` |
| `IErrorCatalog` | Stable code, HTTP status and localized text from `platform_db` |

Redis reuses the multiplexer rather than creating a new socket or custom pool per request. A successful development ping verifies connectivity at that moment; it does not guarantee failover or readiness over time.

## Shared.Web

`AddTrustedProxies` configures ASP.NET Core forwarded-header middleware. `HttpContext.GetClientIp()` returns the processed `IPAddress?`, mapping IPv4-mapped IPv6 to IPv4. `ExceptionHandlingMiddleware` translates application exceptions and logs unexpected failures. The library separates HTTP concerns from console/management processes.

```csharp
var ip = HttpContext.GetClientIp();
var geo = geoIpService.Resolve(ip);
```

The GeoIP result contains `CountryCode`, `IsVpn`, `IsProxy`, `IsTor`, `IsHosting`. A missing optional anonymous-IP database yields unknown (`null`) indicators. A country-only database cannot establish VPN use. False means not detected in the applicable data, not proof that no anonymizer exists. A hosting IP is not itself proof of VPN use.

`DatabaseReader` is shared per process; memory mode avoids opening a database on each lookup but is not a guarantee of pinned physical RAM. The local MMDB is configured outside Git; update it through a controlled process and reload/restart as needed. Only the country lookup has been exercised in the reported tests.

See [networking](../../docs/networking.md), [logging](logging.md) and [error handling](error-handling.md).
