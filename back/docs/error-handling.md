# Error handling and localization

`platform_db.backend_errors` maps stable error codes to HTTP statuses (400–599); `backend_errors_localization` maps `(code, language)` to localized messages. `IErrorCatalog` reads the requested translation, with English fallback. The development seeds include common codes such as `UNAUTHORIZED`, `FORBIDDEN`, `VALIDATION_ERROR`, `INTERNAL_ERROR` and `SERVICE_UNAVAILABLE`.

## Application error

```csharp
throw new BackendException("UNAUTHORIZED");
```

Example response (Russian locale):

```json
{
  "error": {
    "code": "UNAUTHORIZED",
    "message": "Необходима авторизация",
    "trace_id": "0123456789abcdef0123456789abcdef"
  }
}
```

HTTP status: 401. The client should branch on the stable code/status rather than translated text.

## Unexpected failure

The HTTP middleware catches downstream exceptions, uses a generic `INTERNAL_ERROR` response for unknown failures, and attempts a bounded insert into `server_error_logs`. It does not expose SQL, exception messages or stack traces to the client. A catalog lookup failure must not prevent a generic response; a logging failure falls back to diagnostics instead of recursively logging to the same unavailable database. A response that has already started cannot be replaced safely.

## Language selection

Current public-request behavior: `Accept-Language` with supported English/Russian and default English. A culture provider for the authenticated `lang` claim has been introduced in the development design; authentication and session fallback are not yet implemented. Once JWT exists, validate the token before consuming claims, prefer the session-derived language in the verified token, then an already-loaded session when appropriate, then the public header/default. Do not fetch a database session solely for language on every request.

## Scope

Manual tests returned localized 401 responses in `en`/`ru` and a generic 500 with a matching trace ID in PostgreSQL. Ordinary 4xx application errors are not automatically inserted as server errors; user-level events should be logged explicitly. Automatic model-validation failures, unmatched 404s, JWT challenges and other framework-generated responses require separate integration if they must use this envelope. Catalog caching and robust failure delivery are not yet established.
