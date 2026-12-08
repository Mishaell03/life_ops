# Database logging and trace correlation

The shared `IEventLogger` writes meaningful user events and internal server errors into `events_db`. It is not an automatic database sink for every `ILogger` message or every HTTP request. Diagnostic startup messages and an emergency logging fallback may still appear on stdout/stderr.

## Tables

| `user_event_logs` | `server_error_logs` |
| --- | --- |
| User/session IDs (nullable) | Service name and instance ID |
| Event name and optional error code | Error code and exception type |
| Service name and trace ID | Trace ID, sanitized message and stack trace |
| HTTP status / WS close code | Severity (`warning`, `error`, `critical`) |
| Request method and path | Optional request method and path |
| IP (`INET`), country, proxy indicator | Timestamp |
| Device ID, platform, timestamp | |

Both tables generate IDs and timestamps in PostgreSQL. Indexes support common lookups such as trace ID, time and user/event or service. Application role grants permit inserts, not arbitrary history modification.

## Usage

Register `AddEventLogging("AuthService", builder.Configuration["INSTANCE_ID"])` after configuring the `events_db` provider. Use the injected `IEventLogger`:

```csharp
await eventLogger.LogUserEventAsync(new UserEvent
{
    Event = "auth.login_failed",
    ErrorCode = "UNAUTHORIZED",
    HttpStatusCode = 401,
    RequestMethod = "POST",
    RequestPath = "/auth/login",
    IpAddress = ip,
    CountryCode = geo.CountryCode,
    IsProxy = geo.IsProxy
}, cancellationToken);
```

This is an illustrative future auth call, not an existing endpoint. Explicitly record meaningful user actions and avoid duplicate records. The service/instance identity is attached by the logger. `LogServerErrorAsync` accepts a `ServerError` model. Both methods use parameterized SQL with the primary provider and independent operations; they are not one atomic transaction with business data.

## Trace correlation

`Activity.Current?.TraceId.ToString()` supplies the W3C-style 32-hex trace identifier when available. It identifies a distributed request chain, not a user or session. Independent requests normally have different trace IDs. Across services, preserve tracing context; OpenTelemetry export is a future integration.

```sql
SELECT u.event, u.trace_id, s.service_name, s.message
FROM user_event_logs u
JOIN server_error_logs s ON s.trace_id = u.trace_id
ORDER BY u.created_at DESC;
```

Not every user event has a server error. A trace can have several records in either table.

## Failure and data protection

Direct database writes may throw if `events_db` is unavailable. The HTTP exception handler bounds its attempt and uses a console fallback; this does not guarantee durable audit delivery. A queue/outbox, retry policy and retention strategy remain future work. Avoid logging credentials, tokens, private keys, query strings or raw exception messages that may contain sensitive data. Limit access and protect logs as personal/security-sensitive data.

Manual development checks confirmed inserts into both tables and matching trace IDs between an HTTP 500 response and its server-error record. Failure injection and high-throughput tests remain to be done.
