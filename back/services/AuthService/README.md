# AuthService

ASP.NET Core authentication service with DPoP-bound sessions, JWT access tokens, refresh tokens and encrypted recovery keys.

From `back/` after starting and migrating infrastructure:

```bash
dotnet run --project services/AuthService/AuthService.csproj
```

Use the logged listening address; Swagger UI is available in Development at `/swagger`. The service registers platform, directory, events and named identity-shard providers, Redis, GeoIP, logging and error catalog. HTTP middleware establishes proxy trust and localization/error behavior.

See [backend setup](../../README.md), [shared modules](../../docs/shared-modules.md), [error handling](../../docs/error-handling.md) and [sharding](../../docs/sharding.md).

## Telegram login

`POST /auth/telegram` accepts `device_id` (non-empty UUID), `code` (six ASCII digits) and `language` (`ru` or `en`). The `DPoP` header must contain a fresh ES256 proof for this POST URI. The response is the existing `VerifyResponse`; session verification state is internal and is not included in responses or JWTs.

The client builds the bot link itself. The bot only writes a Redis hash at `auth:tg:device:{device_id}:{jwk_thumbprint}`, where the UUID uses canonical lowercase hyphenated formatting and the RFC 7638 thumbprint uses unpadded Base64URL. Hash fields are `telegram_id` (positive decimal ID), `code_hash` and `attempts` (initially `0`), with a 300-second TTL. The bot must atomically write the hash and its TTL.

`code_hash` is `HEX_UPPER(HMAC_SHA256(secret, UTF8(redis_key + ":" + code)))`. Set `AUTH_TELEGRAM_HMAC_KEY` to the same Base64-encoded random 32-byte secret in AuthService and the bot. No secret is supplied by the example configuration. Configuration is validated during service initialization in all environments.

AuthService validates DPoP before atomically verifying/consuming the challenge with Lua. The fifth incorrect attempt deletes the challenge and returns `AUTH_ATTEMPTS_EXCEEDED`; later requests return `AUTH_CODE_EXPIRED`, as do expired, consumed or unmatched challenges. Incorrect earlier attempts return `AUTH_INVALID_CODE`.

Only AuthService resolves the `tg` identity in the global directory, creates the user on the routed shard without a phone and creates a session through the shared authentication flow. Provider accounts are not automatically merged. Recovery key presence, not previous session count, determines the initial internal `is_verified` state.

## Telegram smoke test

Run `python back/tests/telegram_auth_smoke_test.py` from the repository root. See its module docstring for dependencies and environment variables. Integration cases require explicit `TELEGRAM_SMOKE_ISOLATED=1` and a dedicated test AuthService, Redis and PostgreSQL databases; the Redis URL must identify the same isolated database used by that service. Configure all identity shard DSNs, and set `AUTH_SESSION_VERIFY_AFTER_SECONDS` to the service's value if it differs from the default.

The test never flushes Redis or deletes database rows. It creates fresh synthetic Telegram accounts, removes only its own challenge keys and retains test accounts for inspection. It ages only its own session to test automatic verification. Without isolation opt-in, integration cases are skipped; the DPoP helper check still runs offline.

## Yandex ID login

Optional Authorization Code flow with S256 PKCE. Configure in the existing environment:

| Variable | Value |
| --- | --- |
| `AUTH_YANDEX_ENABLED` | `false` by default; set `true` to enable |
| `AUTH_YANDEX_CLIENT_ID` | Registered Yandex OAuth application ID |
| `AUTH_YANDEX_CLIENT_SECRET` | Application secret, backend only |
| `AUTH_YANDEX_REDIRECT_URIS` | Comma-separated exact allowed client callback URIs |

Enabled configuration is validated at startup. Disabled Yandex needs no credentials and does not affect Telegram. Register the same callback URIs in Yandex OAuth. HTTPS callbacks, loopback HTTP callbacks and explicitly configured custom app schemes with a host are supported; userinfo and fragments are forbidden. Matching is case-sensitive and exact (including path, query and trailing slash). No phone or email permission is required for account resolution.

### Endpoint contracts

Both endpoints require a fresh ES256 `DPoP` proof for their respective POST URI. Keep the same device UUID and DPoP key throughout the flow.

`POST /auth/yandex`:

```json
{"device_id":"11111111-1111-4111-8111-111111111111","redirect_uri":"https://client.example/yandex/callback","language":"en"}
```

Returns `{"authorization_url":"https://oauth.yandex.ru/authorize?...","expires_in":600}`. Open this URL in the browser. The service stores a random state and PKCE verifier in a 10-minute Redis challenge bound to the device and validated DPoP thumbprint. The verifier never goes to the client.

Yandex redirects to the **client frontend/app**, not this service's POST callback. The client must validate the returned state against its initiated flow, then submit it with the returned code using its original DPoP key:

`POST /auth/yandex/callback`:

```json
{"device_id":"11111111-1111-4111-8111-111111111111","state":"<state from authorization URL>","code":"<Yandex authorization code>"}
```

Returns the existing `VerifyResponse`: `access_token`, `refresh_token`, `token_type` (`DPoP`), `user_id`, `session_id`, `session_expires_at`, and nullable `recovery_key`. Redirect URI and language come only from the stored challenge. The backend exchanges the code and verifier at Yandex, then retrieves and validates the stable account `id` and application `client_id` from the official identity API. OAuth tokens are not returned or persisted. The `ya` account resolves through the existing directory and identity-shard user/session/recovery flow; phone is optional, no accounts are merged, and existing blocked/session-verification rules remain unchanged.

Challenge consumption is atomic and occurs **before** code exchange. Replay/concurrent consumption cannot exchange twice. After any exchange failure or cancellation, start a new authorization. Binding failures do not consume the challenge. A client receiving Yandex's access-denied/error redirect should discard that flow and restart if needed; no callback with an empty code is required.

Errors use the existing catalog: `BAD_REQUEST` for invalid input, redirect or binding; `AUTH_INVALID_DPOP_PROOF` for invalid/replayed proofs; `AUTH_CODE_EXPIRED` for missing, expired or consumed state; `AUTH_INVALID_CODE` for provider-rejected codes; `AUTH_USER_BLOCKED` for blocked users; `SERVICE_UNAVAILABLE` for disabled Yandex, Redis failure, provider timeout/failure or invalid provider responses. Provider HTTP requests have a 10-second timeout, 64 KiB response bound, no redirects and no HTTP-client logging. Do not enable request-body/header logging or persist callback URLs containing codes in client/proxy logs.

Official references: [Authorization Code and PKCE](https://yandex.ru/dev/id/doc/ru/codes/code-url.md), [identity API](https://yandex.ru/dev/id/doc/ru/user-information.md).

### Network and transaction boundaries

- Exactly two client-to-AuthService requests: initialize authorization, then complete authentication in the callback. Profile retrieval, account resolution/creation, session creation and token issuance are internal steps, not additional endpoints. No polling or synchronous calls to other LifeOps services are introduced.
- Each request uses the existing Redis DPoP replay check. Challenge creation and bound one-time consumption each use one Lua invocation, including TTL or deletion; no separate challenge lookup/expiry/delete round trips are needed.
- The callback makes two dependent Yandex HTTP requests: exchange the code, then retrieve the verified identity using the returned token. They cannot safely run concurrently. `IHttpClientFactory` reuses handler/connection pools; existing PostgreSQL pools and the Redis multiplexer are reused.
- Directory resolution retains its transaction-scoped provider lock to serialize concurrent registration. Only pending accounts require shard creation and directory activation. The resolved directory/user objects are passed onward, not fetched again by the Yandex flow. Existing shard ownership checks remain in place.
- Session creation retains its transaction-local blocked-user check and shared row lock: an earlier read cannot safely replace this check during concurrent blocking. Recovery lookup, initial verification state and session insertion share the existing SQL statement, which returns session/recovery data directly for the response. JWT issuance is local.
- Dependencies are deliberately sequential: consume state before provider exchange, verify identity before directory writes, and establish the user before session creation. Challenges live in shared Redis, not instance memory; no sticky sessions or speculative cache is required.

### Automated tests

From the repository root:

```bash
REDIS_SERVER_BIN=/path/to/redis-server POSTGRES_TEST_BIN=/path/to/postgresql/bin \
  dotnet test back/Messenger.slnx
dotnet build back/services/AuthService/AuthService.csproj
```

`AuthService.Tests` starts disposable Redis/PostgreSQL processes on private Unix sockets (no TCP listeners), loads the existing schemas into a temporary directory, and removes only its own infrastructure afterward. It never loads `.env` or connects to existing databases/Redis. Without binary paths, infrastructure-dependent tests are explicitly skipped. PostgreSQL must run as a non-root user; integration tests also require platform support for the existing ML-DSA-65 JWT signing algorithm.

Tests mock **all external Yandex HTTP responses** and cover registration, re-login, concurrency, real two-shard routing/ownership guards, recovery/session semantics, blocked accounts, DPoP/device binding, expiry/replay, provider failures and Redis unavailability. Telegram regression includes a real directory/shard/session flow with Yandex disabled. These are not real-provider integration tests: a registered Yandex application and an interactive consent/login with the actual client redirect remain necessary for deployment smoke testing.
