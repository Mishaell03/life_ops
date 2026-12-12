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
