# AuthService

ASP.NET Core authentication service with DPoP-bound sessions, JWT access tokens, refresh tokens and encrypted recovery keys. See the [complete Python migration inventory](#python-to-c-migration-parity) for route mapping and compatibility requirements.

## Current profile and logout

`GET /auth/profile` returns the authenticated user's stored profile:

```json
{"name":"Иванов Иван Иванович","phone":"+79991234567"}
```

`name` is the existing profile name (full name if stored); missing name/phone values are `null`. The phone is decrypted only on the backend. The `email` field is omitted when absent. Email is not stored in the current identity schema, so it is currently omitted from all profile responses; this endpoint does not request additional provider permissions or change the schema. No user ID parameter is accepted: the user and current session come from the validated JWT/DPoP identity. The shard primary rechecks session expiry/revocation, key binding and user blocking under row locks before reading personal data. Responses are not cached.

The existing `POST /auth/logout` takes no body and returns **204 No Content**. It revokes only the current session and clears its refresh-token hash, leaving other sessions intact. After success, the client should delete its local access/refresh credentials. The revoked session cannot read the profile or refresh its tokens.

Both endpoints require `Authorization: DPoP <access_token>` and a fresh `DPoP` proof for the endpoint's method/URL, including the access-token hash (`ath`).

## Recovery key maintenance

`POST /auth/recovery` creates the encrypted recovery key (same-payload retry is idempotent; another existing payload is `RECOVERY_KEY_ALREADY_EXISTS`). `GET /auth/recovery` returns it; `PUT /auth/recovery` replaces it. All require current JWT/resource DPoP authentication and primary, fenced validation of the current session/key/account. Missing recovery data maps to existing `NOT_FOUND`.

Payload fields remain standard Base64 JSON: `salt` (16 decoded bytes), `encrypted_master_key` (32), `nonce` (12), `tag` (16). Invalid lengths map to `VALIDATION_ERROR`; invalid JSON/Base64 is rejected by MVC. The service never receives passwords or plaintext keys. Creation does not change existing session trust. Retrieval permits any current session; update requires both `is_verified=true` and session age **at least 3 days**, independently of configurable age-based refresh verification. An ineligible session returns `FORBIDDEN`. Session/user locks and the recovery-row lock protect concurrent authorization/modification; eligible simultaneous replacements serialize with last-writer-wins semantics, as in Python. No new key generation, deletion or provider/session management endpoints are introduced.

## Device initialization and bootstrap

Authenticated resource-DPoP `POST /session/device` accepts `app_version`, `device_name`, `platform` and returns `{"success":true}`. Name is 3–32 ASCII letters/digits/underscore/hyphen; version is 1–32 with those characters **plus dots**, matching existing `0.1.0` seeds (the Python regex accidentally rejected its own examples). Platform is `android|ios|web|windows|linux|macos`. Fully initialized sessions reject reinitialization with `CONFLICT`; partial metadata can be completed. Concurrent initialization locks the current session, so only one succeeds.

`POST /session/bootstrap` accepts `app_version` and `device_name`, returning `is_session_need_update`, `is_updated`, nullable `release_notes` in one request. It requires initialized metadata (`AUTH_REGISTRATION_INCOMPLETE` otherwise), validates the requested version for the stored platform, reports renewal when expiry is within 90 days, and includes target-version user notes only when the version changed. As in Python, bootstrap validates the supplied name but does **not** rewrite initialized name/version. Unknown versions map to `NOT_FOUND`; `is_force_update` versions map to `FORBIDDEN`. Current session/user/key checks use the fenced shard primary; version/force-update reads use the platform primary, not a stale replica. Device initialization keeps its bounded shard row locks during the small platform read, so invalid/revoked/duplicate sessions are rejected before version lookup and authorization cannot change before the metadata write. Only identity is written; there is no distributed transaction. Bootstrap releases its read transaction before retrieving version information.

## Access refresh versus session lifetime renewal

Keep using `POST /auth/refresh` with the existing refresh token and a fresh token-endpoint DPoP proof (no access-token Authorization header). Omitted/false `renew_session` preserves current behavior: a new short-lived access JWT, the **same refresh token and session expiry**, and existing age-based verification on refresh.

To migrate legacy `/session/refresh`, send `{"refresh_token":"...","renew_session":true}` to this same endpoint. The locked primary session must already be verified, active, unrevoked, owned by a non-blocked user and bound to the proof key, with **at most 90 days remaining**. Too recent is `CONFLICT`; unverified is `FORBIDDEN`; invalid/expired/revoked credential is `AUTH_INVALID_REFRESH_TOKEN`. Successful renewal returns the same authentication fields/user/session IDs, rotates the refresh secret in the unchanged `v1` format, records `token_rotated_at` and extends expiry by configured `AUTH_REFRESH_TTL_SECONDS` (default 180 days). Only the hash is stored. Concurrent renewal of the same credential has one winner. The previous refresh secret stops working immediately; already-issued access JWTs retain their original bounded lifetime and are not globally invalidated by secret rotation. Migrated resource operations still validate current session/account state on primary.

Renewal does not create sessions, change DPoP keys, modify recovery material or bypass existing age-verification policy. Do not retry an uncertain renewal commit with guesses or retain both secrets as valid: the unchanged schema stores one current hash and cannot replay a lost response. Persist the returned credential atomically on the client; if delivery/commit is uncertain, restart login. No duplicate `/session/refresh` endpoint is introduced.

## User event audit

HTTP actions emit existing operation events (`LOGIN_SUCCESS`, `YANDEX_LOGIN_SUCCESS`, `CREATED_YANDEX_LINK`, `RECOVERY_KEY_CREATED/GET/UPDATED`, `FILLED_DEVICE_INFO`, `SUCCESS_BOOTSTRAP_SESSION`, `SUCCESS_UPDATE_BOOTSTRAP_SESSION`, `SUCCESS_UPDATE_SESSION`, `SUCCESS_DEVICE_TRANSFER`) through the existing `IEventLogger`/events database. Ordinary access refresh and logout are distinguished as `ACCESS_TOKEN_REFRESHED`/`SESSION_LOGOUT`; explicit provider links have their own success labels. Combined QR initialization/connection emits `QR_WS_CONNECTED` (replacing the separate legacy create/connect operations), then `SUCCESS_QR_WS` and `QR_WS_DISCONNECTED`. Errors use the resolved catalog code and status; pre-action JWT/DPoP and MVC validation failures are also audited. Liveness is not logged to the events database.

Metadata is limited to signed user/session IDs, validated device UUID/platform when available, static route/method, trace ID, response/close status and existing GeoIP result. Optional database-only device metadata is not fetched solely to fill audit columns. No body/header/query logging, proof/code/token fields, key envelopes, passwords, private keys or exception messages are serialized to user events. Each audit write uses the events **primary**, is awaited with a 2-second bound and is best effort after business work; logging failure cannot roll back a successful credential/key operation. There is no unbounded task/queue or synchronous I/O wrapper. An unavailable platform error catalog retains a generic localized `SERVICE_UNAVAILABLE`/503 fallback for an infrastructure outage, without adding SQL error seeds.

## Running

From `back/` after starting and migrating infrastructure:

```bash
dotnet run --project services/AuthService/AuthService.csproj
```

Use the logged listening address; Swagger UI is available in Development at `/swagger`. The service registers platform, directory, events and named identity-shard providers, Redis, GeoIP, logging and error catalog. HTTP middleware establishes proxy trust and localization/error behavior.

See [backend setup](../../README.md), [shared modules](../../docs/shared-modules.md), [error handling](../../docs/error-handling.md) and [sharding](../../docs/sharding.md).

## Telegram login

`POST /auth/telegram` accepts `device_id` (non-empty UUID), `code` (four ASCII digits, including leading zeroes) and `language` (`ru` or `en`). The `DPoP` header must contain a fresh ES256 proof for this POST URI. The response is the existing `VerifyResponse`; session verification state is internal and is not included in responses or JWTs.

The client builds the bot link itself. The bot only writes a Redis hash at `auth:tg:device:{device_id}:{jwk_thumbprint}`, where the UUID uses canonical lowercase hyphenated formatting and the RFC 7638 thumbprint uses unpadded Base64URL. Hash fields are `telegram_id` (positive decimal ID), `code_hash` and `attempts` (initially `0`), with a 300-second TTL. The bot must atomically write the hash and its TTL.

`code_hash` is `HEX_UPPER(HMAC_SHA256(secret, UTF8(redis_key + ":" + code)))`. Set `AUTH_TELEGRAM_HMAC_KEY` to the same Base64-encoded random 32-byte secret in AuthService and the bot. No secret is supplied by the example configuration. Configuration is validated during service initialization in all environments.

AuthService validates DPoP before atomically verifying/consuming the challenge with Lua. The fifth incorrect attempt deletes the challenge and returns `AUTH_ATTEMPTS_EXCEEDED`; later requests return `AUTH_CODE_EXPIRED`, as do expired, consumed or unmatched challenges. Incorrect earlier attempts return `AUTH_INVALID_CODE`.

Only AuthService resolves the `tg` identity in the global directory, creates the user on the routed shard without a phone and creates a session through the shared authentication flow. Provider accounts are not automatically merged. Recovery key presence, not previous session count, determines the initial internal `is_verified` state.

## Telegram smoke test

Run `python back/tests/telegram_auth_smoke_test.py` from the repository root. See its module docstring for dependencies and environment variables. Integration cases require explicit `TELEGRAM_SMOKE_ISOLATED=1` and a dedicated test AuthService, Redis and PostgreSQL databases; the Redis URL must identify the same isolated database used by that service. Configure all identity shard DSNs, and set `AUTH_SESSION_VERIFY_AFTER_SECONDS` to the service's value if it differs from the default.

The test never flushes Redis or deletes database rows. It creates fresh synthetic Telegram accounts, removes only its own challenge keys and retains test accounts for inspection. It ages only its own session to test automatic verification. Without isolation opt-in, integration cases are skipped; the DPoP helper check still runs offline.

## Yandex ID login

Optional Authorization Code flow with S256 PKCE. Configure in the existing environment:

New Yandex registrations also preserve legacy optional profile initialization from the **verified backend profile response**: display/real/first name (bounded to 64 Unicode characters without controls) and a bounded official Yandex avatar URL. These use the existing `users.name`/`img` columns and the existing profile HTTP response. Existing users and linking operations never have their profile overwritten. Avatar downloading/MinIO copying was a legacy TODO and is not introduced here.

| Variable | Value |
| --- | --- |
| `AUTH_YANDEX_ENABLED` | `false` by default; set `true` to enable |
| `AUTH_YANDEX_CLIENT_ID` | Registered Yandex OAuth application ID |
| `AUTH_YANDEX_CLIENT_SECRET` | Application secret, backend only |
| `AUTH_YANDEX_REDIRECT_URL_WEB` | Exact callback URI for `web` |
| `AUTH_YANDEX_REDIRECT_URL_MOBILE` | Exact app callback URI for `android`, `ios`, `windows`, `linux`, `macos` |

Enabled configuration requires both redirect URLs and is validated at startup. Disabled Yandex needs no credentials and does not affect Telegram. Register the same callback URIs in Yandex OAuth. HTTPS callbacks, loopback HTTP callbacks and explicitly configured custom app schemes with a host are supported; userinfo and fragments are forbidden. Callback URIs are used exactly as configured (including path, query and trailing slash). No phone or email permission is required for account resolution. Replace the former `AUTH_YANDEX_REDIRECT_URIS` setting with these two platform-specific settings.

Yandex challenge creation has distributed, fixed-window limits of **60 per client IP per 600 seconds** and **10 per validated DPoP thumbprint per 600 seconds**. Both must pass; changing the device UUID does not reset them. Counters and challenge creation share the existing Lua invocation, counters expire without sliding extension, and rejected requests return `TOO_MANY_REQUESTS`. IP comes only from `Connection.RemoteIpAddress` after the existing trusted-forwarded-header middleware, never directly from a client header. Configure known proxies and allowed hosts correctly at deployment; an unknown IP shares one fail-closed quota. IPv4-mapped IPv6 addresses use their IPv4 bucket. Rate-counter keys hash IP addresses and contain no raw IP.

### Endpoint contracts

Both endpoints require a fresh ES256 `DPoP` proof for their respective POST URI. Keep the same device UUID and DPoP key throughout the flow.

`POST /auth/yandex`:

```json
{"device_id":"11111111-1111-4111-8111-111111111111","platform":"web","language":"en"}
```

The client sends only the platform (`android`, `ios`, `web`, `windows`, `linux`, `macos`), never a redirect URI. Like the Python service, the backend selects the web callback for `web` and the mobile/app callback for every other supported platform. Unknown platforms return `BAD_REQUEST`.

Returns `{"authorization_url":"https://oauth.yandex.ru/authorize?...","expires_in":600}`. Open this URL in the browser. The service stores the selected redirect URI, a random state and PKCE verifier in a 10-minute Redis challenge bound to the device and validated DPoP thumbprint. The verifier never goes to the client.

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

## QR login and encrypted device transfer

Exactly **one WebSocket connection from the new device and one approval POST from the trusted device** complete a successful login. There is no HTTP initialization, status polling, key lookup, completion or token endpoint for QR. No user or directory provider identity is created: `qr` is only the new session's authentication method. Production transport must be HTTPS/WSS.

### WebSocket `/auth/qr`

Configure `AUTH_QR_ALLOWED_ORIGINS` as comma-separated exact browser origins, for example `https://app.example` (no trailing slash). Only HTTPS or loopback HTTP origins are accepted. Empty configuration denies all requests carrying `Origin`; absent Origin is permitted for native clients because this flow uses an explicit proof, not cookies. `null`, mismatched and multiple Origins are rejected before upgrade. Keep trusted proxy/host configuration consistent across instances.

Connect to `wss://auth.example/auth/qr`. Within **10 seconds**, send one text JSON initialization message (fragmentation is supported, total maximum **8192 bytes**):

```json
{"device_id":"11111111-1111-4111-8111-111111111111","language":"en","recipient_public_key":"<canonical padded Base64 X25519 public key, 32 bytes>","dpop":"<fresh ES256 proof>"}
```

The proof uses **`htm=GET`, `htu=https://auth.example/auth/qr`**: the external HTTP(S) upgrade URI, **not** `wss://`, without query or fragment. Include any externally visible path base and non-default port exactly as in the HTTP request. Local `ws://` tests use `htu=http://...`. The existing validator checks signature, P-256 public JWK, time and shared Redis replay protection. Browser clients put the proof in this initial frame; no custom handshake header is required. No challenge exists until validation succeeds. Do not send proofs/tokens in URL query parameters. After initialization, further application messages are protocol errors; WebSocket control ping/pong and close remain supported.

Server challenge response:

```json
{"type":"challenge","expires_in":120,"qr_payload":{"challenge_id":"<43-character random Base64URL identifier>","device_id":"11111111-1111-4111-8111-111111111111","jkt":"<new device DPoP thumbprint>","recipient_public_key":"<same X25519 key>","crypto_version":"ecdh-x25519-hkdf-aes-gcm-v1"}}
```

Encode the `qr_payload` object itself as QR JSON. It contains the recipient key, so scanning needs no key-retrieval request. It contains **no** JWT, refresh token, private key or plaintext master key. The recipient must verify that the returned UUID, thumbprint and public key match its initialization. The trusted app must use its configured AuthService address, never an arbitrary approval URL from scanned data, display a device-transfer confirmation and require explicit user consent. Do not scan QR codes from untrusted remote sources; QR relay/phishing is not prevented by encryption alone.

### `POST /auth/qr/approve`

Requires the existing `Authorization: DPoP <access_token>` and fresh resource `DPoP` proof bound to this POST URI, including `ath`. Maximum request body is **4096 bytes**. Identity comes only from signed JWT `sub`/`sid`/`cnf.jkt`, never the body:

```json
{"challenge_id":"<scanned identifier>","recipient_public_key":"<exact scanned X25519 key>","device_transfer":{"crypto_version":"ecdh-x25519-hkdf-aes-gcm-v1","encrypted_master_key":"<Base64 ciphertext, 32 bytes>","nonce":"<Base64 nonce, 12 bytes>","tag":"<Base64 GCM tag, 16 bytes>","sender_public_key":"<Base64 trusted device X25519 public key, 32 bytes>"}}
```

The backend validates canonical padded Base64, lengths, supported crypto version, canonical/non-low-order X25519 keys, and exact recipient equality with Redis. It only relays the envelope; it cannot validate GCM authentication or prove decryption. Successful approval returns **204 No Content**, never tokens. Current shard state must show the authenticated approving session is verified, active, unexpired, unrevoked, owned by a non-blocked user and bound to the JWT's validated DPoP key. Unauthorized or key-substituted approvals do not change the challenge.

### Existing Flutter key transfer contract

Use `CryptoService.exportMasterKeyForDevice(recipientPubKeyB64: ...)` / `KeyPairService.encryptForRecipient` from the existing Flutter code, unchanged cryptographically:

1. Keys for transfer are **X25519**, separate from the **P-256 ES256 DPoP** keys. Never reuse DPoP keys for ECDH.
2. Derive the X25519 shared secret from the sender private key and scanned recipient public key.
3. Generate a fresh random **12-byte nonce for every encryption**. HKDF-SHA256 uses the raw shared secret as input key material, that nonce as **salt**, UTF-8 `lifeops-ecdh-aes-gcm-v1` as **info**, and a 32-byte output.
4. Encrypt the raw **32-byte master key** using AES-256-GCM, with the same nonce, **empty AAD** and a **16-byte tag**. Ciphertext excludes the tag. Encode fields as standard padded Base64, not Base64URL. Version is exactly `ecdh-x25519-hkdf-aes-gcm-v1`.
5. On the recipient, `KeyPairService.decryptForSender` derives the same key using the retained recipient private key and returned sender public key. Authenticate the tag, require 32 plaintext bytes, then import into secure master-key storage. Discard tokens and restart on failure (use existing authenticated logout to revoke a received session when possible).

No additional cryptographic protocol, salt field, backend decryption, recovery-key overwrite or private-key upload is introduced. The existing v1 envelope has no challenge AAD or externally authenticated sender-key fingerprint; do not claim stronger properties than its authenticated HTTP approval and server-side recipient binding provide.

### Completion and session trust

The same WebSocket returns:

```json
{"type":"authenticated","authentication":{"access_token":"...","refresh_token":"...","token_type":"DPoP","user_id":"...","session_id":"...","session_expires_at":"...","recovery_key":null},"device_transfer":{"crypto_version":"ecdh-x25519-hkdf-aes-gcm-v1","encrypted_master_key":"...","nonce":"...","tag":"...","sender_public_key":"..."}}
```

`authentication` is the existing `VerifyResponse` shape. Tokens bind exclusively to the **new** DPoP key. The user's password-protected recovery key is neither returned by this flow nor modified. QR sessions start with **`is_verified=false` even when no recovery key exists**. Trusted approval authorizes login, not a claim that decryption succeeded. The existing configured age-based verification on refresh remains unchanged (`AUTH_SESSION_VERIFY_AFTER_SECONDS`, default 3 days); until verified, this session cannot approve another QR transfer. No trust flag is added to JWTs/responses.

**Age-based session verification is not proof of master key possession.** It is the existing session trust policy only: a device can become verified through age/refresh without demonstrating that it decrypted or even possesses the master key. QR approval and provider linking rely on that policy, not on a claim of cryptographic key possession.

### Redis lifecycle, limits and cross-instance delivery

`auth:qr:challenge:{id}` is authoritative, with **120-second TTL** and atomic **pending → approved → consumed** transitions. It binds UUID, new DPoP thumbprint, recipient key, language and an unguessable connection-owner lease. Approval stores approving user/session/thumbprint plus the encrypted envelope and publishes a notification in the **same Lua operation**, without extending TTL. Consumption verifies all new-device/owner bindings and marks consumed **before** attempting SQL. Consumed tombstones remain until the original TTL. No refresh token or access token is stored in Redis.

The owner subscribes to the challenge-specific Redis channel, then checks persisted state. Thus approval before/during subscription cannot be missed. Notifications only wake a state check; they carry no secrets and cannot authorize login. Different instances share Redis and PostgreSQL; no sticky session or authoritative local dictionary is used. Redis connection loss terminates the waiting flow rather than silently waiting on a broken subscription. No PostgreSQL connection/transaction is held while waiting.

Distributed admission is atomic and bounded: **2000 concurrent QR connections globally**, **10 per trusted IP**, **30 handshake admissions/IP per fixed 60 seconds**. After validated initialization: **2 concurrent challenges per DPoP thumbprint**, **5 creations/thumbprint per fixed 60 seconds**. Changing UUID/IP cannot bypass thumbprint quotas. Connection leases expire after **135 seconds** and stale sorted-set entries are pruned on admission; normal cleanup releases them. Quota windows are not refunded on disconnect. The socket has a 135-second overall deadline plus bounded close/cleanup grace; initialization and challenge expiry impose shorter deadlines. Limits return existing `TOO_MANY_REQUESTS`. These scripts use the existing shared Redis deployment, not a Redis Cluster multi-slot workflow.

Authenticated QR approvals additionally allow **10 attempts per session and 30 per user per fixed 60 seconds**. One Redis Lua invocation checks/increments both counters before opening any PostgreSQL transaction. IDs come from validated JWT/resource-DPoP authentication, never the body. Rotating challenge IDs does not reset either quota; rotating sessions does not reset the user quota. Valid-shaped expired, unauthorized-current-session, duplicate and recipient-mismatch attempts consume quota; malformed bodies are rejected without database work. Rejected quota checks do not extend TTL or spend more quota. Redis failure fails closed before PostgreSQL; limits use `TOO_MANY_REQUESTS` and need no new configuration/dependency.

Network operations have specific purposes: one admission Lua, existing DPoP replay SET, one creation Lua, subscription plus persisted-state check, then one consumption Lua on notification. Approval has one quota Lua before its fenced trust-check transaction, followed by one approval/publish Lua. Completion uses the existing fenced shard/session transaction: lock/recheck user and approving session against concurrent blocking/revocation, check expiry again at insertion, insert the unverified session and return token metadata. It performs no directory/provider resolution or recovery lookup for QR. JWT signing is local. SQL writes with dependent state are not parallelized. Redis multiplexer, PostgreSQL pools and existing JWT algorithms/formats are reused. Cleanup unsubscribes and releases leases/challenges with one Lua call.

### Failures and recovery

Before upgrade, normal HTTP errors apply. After upgrade, terminal errors are `{"type":"error","error":{"code":"..."}}`, followed by close. Existing codes cover invalid input/binding/proof (`BAD_REQUEST`, `AUTH_INVALID_DPOP_PROOF`), expired/cancelled challenge (`AUTH_CODE_EXPIRED`), duplicate approval/consumption (`CONFLICT`), invalid current trust/account state (`FORBIDDEN`), quota (`TOO_MANY_REQUESTS`) and unavailable Redis/PostgreSQL/frozen routing (`SERVICE_UNAVAILABLE`). Error details and encrypted material are not logged.

Disconnect cancels pending work, unsubscribes, releases leases and removes the owner's unconsumed challenge when Redis is available. TTL/leases bound abandoned state after a crash. A consumed challenge is never retried, including SQL timeout/unknown commit outcomes. Generate one session ID before SQL; on known failed delivery or uncertain commit, attempt revocation of that ID using a separate bounded fenced transaction. If cleanup is unavailable, the bucket is frozen, or the process crashes between commit and cleanup, the session may remain until ordinary expiry/revocation. Refresh secrets exist only in process memory until delivery, not Redis. A successful WebSocket send is transport acceptance, **not** application receipt or decryption acknowledgement; that unavoidable delivery window is not represented as exactly-once delivery. On any terminal failure, start a fresh QR flow. Do not reconnect to resume/consume the old challenge.

### Required client integration and tests

Replace the legacy Flutter `POST /qr` then WebSocket-with-code flow with the single initialization frame above, keep the same ES256 and X25519 keys for the lifetime of that flow, render the full returned QR payload, and migrate approval to the new authenticated POST contract. Handle `challenge`, `authenticated`, `error` and socket close; only persist/use credentials after validating and decrypting the envelope. Add a narrow secure-import wrapper around the existing private `CryptoService._importMasterKey` after `KeyPairService.decryptForSender`; no full Flutter rewrite is included here. Existing legacy route/model contracts are not wire-compatible with this API.

`AuthService.Tests` includes real MVC/WebSocket middleware, ML-DSA JWT/resource DPoP, two application instances with independent Redis connections, real disposable directory/two-shard databases, concurrent state transitions, expiry, quotas, revoked/unverified/expired sessions, blocking, frozen buckets, Redis loss and synthetic database/unknown-commit/delivery failures. Yandex external HTTP remains mocked. An offline interoperability vector reproduces the existing Flutter crypto math with published RFC 7748 test keys (not a Flutter runtime test):

```bash
python back/tests/qr_transfer_contract_test.py  # requires cryptography
```

The same vector is relayed unchanged in the cross-instance WebSocket test. Interactive Flutter scanning/secure-storage integration and real-provider Yandex OAuth consent/login remain separate deployment smoke tests; neither is claimed by mocked/in-process tests.

## Explicit Telegram/Yandex provider linking

An existing account can own both `tg` and `ya` mappings. Linking reuses the **same three login routes**, with no new public endpoints. There is no automatic merging, provider replacement/transfer, unlinking or linking by phone/email/name. QR remains a session transfer method and never writes provider mappings.

### Authentication and intent

Telegram and Yandex initialization requests accept optional `intent: "login" | "link"`, default **`login`**. Existing anonymous requests and login JSON responses remain unchanged. For login, send the usual token-endpoint DPoP proof without an Authorization header. An already resource-authenticated request marked `login` is rejected, not subjected to another replay check.

For `link`, send **`Authorization: DPoP <current_access_token>`** and a fresh **resource** DPoP proof (`htm=POST`, exact HTTP(S) route URI, `ath` bound to that access token). Reuse the current session's ES256 key, not a newly generated login key. The JWT must authenticate successfully even though these routes allow anonymous login. Missing/invalid token, missing/invalid `ath`, wrong key or replay fails authentication; explicit link never falls back to login. The controller reuses the authentication handler's cached success and key binding, so each resource proof is validated/registered only once.

The current shard must also show the signed `sub`/`sid`/`cnf.jkt` belongs to an active, unexpired, unrevoked, **verified** session of a non-blocked user, with the same stored DPoP thumbprint. Body `user_id`, `session_id` or `provider_user_id` never select a target account/identity. Linking relies on existing verified-session semantics, including age-based verification; **it does not establish master key possession** and introduces no new cryptographic proof or step-up mechanism.

### Telegram: one request after obtaining the bot code

Obtain the bot code using the existing device UUID/DPoP thumbprint payload, then:

```http
POST /auth/telegram
Authorization: DPoP <current_access_token>
DPoP: <fresh resource proof for this POST, including ath>
```

```json
{"device_id":"11111111-1111-4111-8111-111111111111","code":"1234","language":"en","intent":"link"}
```

Success is **204 No Content**, including an idempotent same-user/same-Telegram-ID link. The verified Telegram ID comes only from the existing atomic bot-challenge verification. Auth failures/current trust failures do not consume the Telegram challenge. Once external verification succeeds, conflicts or infrastructure failures require a new code and fresh request proof for retry.

### Yandex: the existing initialization and callback requests

Initialize with authenticated resource proof:

```json
{"device_id":"11111111-1111-4111-8111-111111111111","platform":"web","language":"en","intent":"link"}
```

`POST /auth/yandex` returns the existing `authorization_url`/`expires_in` response. Existing creation limits, exact redirects, state, PKCE and provider validation remain unchanged. Redis additionally binds **intent, authenticated user ID and session ID**, alongside UUID, validated DPoP thumbprint, redirect, language and verifier. Initial trust checks finish before Redis creation; no PostgreSQL transaction remains open during browser consent or provider HTTP calls.

After consent, `POST /auth/yandex/callback` must carry the **same authenticated user, session and DPoP key**, plus the same UUID and returned state/code:

```json
{"device_id":"11111111-1111-4111-8111-111111111111","state":"<OAuth state>","code":"<Yandex code>","intent":"link"}
```

The callback's intent is optional: when omitted it is derived from the stored challenge; any supplied value must match that stored intent. **Always send authentication for a linking callback**, preferably with explicit `intent=link` so failed authentication is rejected before challenge handling. Token refresh is allowed only if it preserves the same session/key. A different session, even on the same account/key, is rejected. Login cannot be converted into link or vice versa. Binding/intent failures preserve the challenge and do not call the provider; atomic consumption still precedes exchange. Redis challenges created before the intent field was deployed are treated only as login challenges.

After verified Yandex identity retrieval, linking returns **204 No Content**, not login tokens. Ordinary login callbacks still return the existing authentication response. An expired/revoked/blocked session at callback or final write is rejected even if initialization succeeded.

### Ownership, conflicts and side effects

- An unowned verified provider identity is inserted for the authenticated existing account.
- The exact identity already on that account is idempotent success.
- An identity owned by another user, or another identity occupying this user's same provider slot, returns **`CONFLICT` (409)**. Nothing is transferred or replaced.
- Linking does not create directory/shard users, sessions, tokens or master keys; it never changes the recovery key or shard assignment. Only a provider mapping is added.

Existing `PRIMARY KEY(provider, provider_user_id)` and `UNIQUE(user_id, provider)` remain authoritative; no migration is required. Directory writes use the **same provider-identity advisory lock as login/registration**, followed by a target-user/provider-slot advisory lock, then a single CTE checking the active target, checking conflicts and inserting/idempotently confirming the mapping. `ON CONFLICT DO NOTHING` and existing constraints remain the final safeguard. Independent conflicting operations cannot overwrite mappings.

### Cross-database authorization and failure model

Linking first checks current shard trust before spending a provider challenge. **After provider verification**, a fresh fenced shard transaction rechecks user/session/key/trust and holds shared locks on the user and session rows while a separate short directory transaction writes and commits the mapping. Under healthy connections, concurrent blocking, revocation or key/session mutation must wait for these locks. Directory SQL also checks the session expiry timestamp after advisory-lock waits. Trust checks/final writes use 5-second cancellation deadlines; synchronized database/service clocks are required for expiry checks. Provider network requests never run inside either transaction. Pool/Redis/HTTP reuse and local JWT validation are unchanged.

**These are independent local transactions, not a distributed/atomic commit.** Authorization is decided by the final successful shard check. If the shard connection/backend is lost while the directory write is in flight, its locks may be released and revocation/blocking may precede the directory commit. This rare failure window can leave an additional login method attached after a concurrently requested revocation/block; strict commit-time cross-database authorization is **not guaranteed**. In the healthy case the row locks serialize those events, as covered by the concurrency test. This implementation does not claim stronger guarantees than that model.

The directory may commit before a later shard-read-transaction acknowledgement fails, a timeout is reported, or the HTTP response is lost. A failure response is therefore **not proof that no mapping was written**. Do not retry automatically or compensate by deleting/transferring a mapping. The user can retry with a fresh verified external challenge and fresh resource proof if their session is still eligible; an already committed same-owner mapping then succeeds idempotently. If authorization has since been revoked, retry is forbidden. No distributed transaction, background workflow, automatic rollback across databases or new provider-management service is introduced.

### Client integration and verification

Add an explicit user-confirmed "link provider" action while keeping anonymous login unchanged. Send `intent=link`, retain the current session's DPoP key, include resource `ath`, keep the Yandex state tied to the initiated linking operation, and retain the same authenticated session through callback. Treat **204** as linking success and **409** as ownership/provider-slot conflict, not an instruction to merge accounts. Do not replace current credentials, regenerate a master key or interpret linking as a login response. No full Flutter rewrite is included.

`ProviderLinkingTests` exercises actual HTTP/MVC/JWT/resource-DPoP optional authentication, real disposable directory/shard databases, both providers, same-user login after linking, idempotency, ownership/slot concurrency, identity fields ignored from the body, trust rejection, replay/wrong keys, OAuth intent/account/session substitution, revocation/blocking during provider HTTP, and row-lock fencing. A synthetic post-directory-commit shard failure demonstrates the documented non-atomic outcome and idempotent fresh retry. Distributed QR approval tests count shard transactions to verify quota rejection happens **before** PostgreSQL work. Yandex external responses are mocked; real-provider OAuth consent testing remains a separate deployment smoke test.

## Python-to-C# migration parity

The source inventory covers **12 Python HTTP operations and 1 WebSocket operation**, including all decorators in `routes/{auth,recovery_key,session,system}.py` and `ws_routes/auth.py`. `MigrationInventoryTests` enumerates those source decorators and checks that every operation has a current C# route. No alias endpoints are added merely to support both implementations. Paths below are the Python `/api/v1` application paths versus the existing C# host's unprefixed routes; configure the gateway/client base path consistently, including DPoP `htu`/PathBase. Legacy Python remains in the repository; the separate Python Telegram bot is unchanged.

In this table, **resource auth** means a locally validated ML-DSA-65 access JWT plus fresh ES256 resource DPoP (`ath`), followed by current primary session/account/key checks for the operation. **Login proof** means the existing token-endpoint DPoP validation. **S** = routed identity primary with epoch/bucket ownership fencing, **D** = directory primary, **P** = platform primary, **R** = shared Redis, **E** = events primary.

| Legacy Python endpoint | Current C# endpoint | Status / request-response differences | Domain / routing | Authentication | Tests |
| --- | --- | --- | --- | --- | --- |
| `POST /api/v1/login/tg` | `POST /auth/telegram` | UUID, 4-digit code, no key-agreement `public_key` in login; JWT/refresh/recovery response instead of opaque `session`/legacy flags; explicit link intent retained | R → D → S; audit E | Login proof, or resource auth + verified session for linking | AuthenticationTests, ProviderLinkingTests; bot cross-runtime verifier tests |
| `POST /api/v1/login/yandex` | `POST /auth/yandex` | Preserved platform-inferred redirect, S256/state/device/key binding and limits; returns `authorization_url`, `expires_in` instead of `link` | R; link trust S; audit E | Login proof, or resource auth for linking | YandexVerificationTests, ProviderLinkingTests |
| `POST /api/v1/login/yandex/callback` | `POST /auth/yandex/callback` | Preserved verified Yandex-ID resolution, no phone merging/requirement; stable UUID account; optional new-user name/avatar initialized from verified profile; same existing C# tokens or link `204` | R → provider HTTP → D → S; audit E | Login proof or same bound link session/resource proof | AuthenticationTests, ProviderLinkingTests, UserEventMigrationTests |
| `POST /api/v1/login/qr` | WebSocket `GET /auth/qr` initialization frame | Intentionally combined into one connection; bounded UUID/DPoP/X25519 initialization, full QR payload includes recipient key; no extra key/status request | R; audit E; no waiting SQL transaction | Fresh GET handshake proof in initial frame; origin/connection/rate checks | QrAuthenticationTests, QrVerificationTests |
| `POST /api/v1/login/qr/device-transfer` | `POST /auth/qr/approve` | Preserved secure envelope relay; recipient binding and existing X25519/HKDF/AES-GCM v1 contract; `204`, no approver tokens; verified-session checks and distributed approval quota | R, S; audit E | Resource auth, current verified approving session | QR pipeline and crypto-vector tests, ProviderLinkingTests quota counters |
| `WEBSOCKET /api/v1/ws/qr` | same WebSocket `/auth/qr` | Intentionally combined with initialization; Redis authoritative state/PubSub across instances, JWT/refresh + encrypted envelope delivery; unverified new QR session, not legacy unconditional trust | R → S; audit E | Bound connection owner/device/key; approving state rechecked in session-create transaction | QrAuthenticationTests, UserEventMigrationTests |
| `POST /api/v1/recovery-key` | `POST /auth/recovery` | Preserved established C# creation route and idempotent same-payload retry; `{success:true}`, exact decoded lengths, no trust escalation or key generation | S; audit E | Resource auth, active current session; verified not required | RecoveryMigrationTests |
| `GET /api/v1/recovery-key` | `GET /auth/recovery` | Migrated; same Base64 `salt`, `encrypted_master_key`, `nonce`, `tag`; missing maps to `NOT_FOUND` | S primary (not replica); audit E | Resource auth, active current session; verified not required | RecoveryMigrationTests, UserEventMigrationTests |
| `PUT /api/v1/recovery-key` | `PUT /auth/recovery` | Migrated; `{success:true}`; verified **and ≥3-day-old** session; authorized concurrent writes serialize as complete payload replacements | S row locks/fencing; audit E | Resource auth plus current verified/age restriction | RecoveryMigrationTests, MigrationAvailabilityTests |
| `POST /api/v1/session/device` | `POST /session/device` | Migrated; same version/name/platform fields and success response; partial initialization supported, duplicate rejected; dotted versions accepted to match actual seeds | S mutation, P version read; audit E | Resource auth and current session validation | SessionLifecycleMigrationTests |
| `POST /api/v1/session/bootstrap` | `POST /session/bootstrap` | Migrated; same `app_version`, `device_name`; same renewal/change flags and nullable target release notes; does not rewrite initialized metadata, matching Python | S current read → P current version/force-update read; audit E | Resource auth, initialized current session | SessionLifecycleMigrationTests |
| `POST /api/v1/session/refresh` | `POST /auth/refresh`, `renew_session:true` | Migrated into existing endpoint; same verified/≤90-days eligibility; rotates current refresh secret and renews configured lifetime, not a legacy bearer `session` response; ordinary refresh unchanged | S update/row lock; audit E | Current refresh credential + bound token-endpoint proof; no access JWT required | SessionRenewalMigrationTests (including concurrent renewal/logout) |
| `GET /api/v1/health/users-service` | `GET /health/users-service` | Migrated; exact `{"status":"ok"}` liveness only; no dependency probes | No DB/Redis required | Anonymous | MigrationInventoryTests |

Legacy Swagger/ReDoc/OpenAPI/static WebSocket documentation are documentation mounts, not extra product operations; use current Development `/swagger`, `/openapi/v1.json` and this WebSocket contract. The legacy idle PostgreSQL `device_transfer` listener has no registered functional callbacks and is not recreated: the actual cross-instance flow already uses Redis Pub/Sub. Model-only `device_push_tokens`/old `device_transfer` tables have no additional routed Python operations; no speculative APIs/tables are introduced. Existing extra C# verification, refresh, logout and provider linking remain intact; no SMS provider, unlinking, bulk session management or new microservice is added.

### Error/localization compatibility without SQL changes

Only existing catalog codes are used. Known errors keep the C# `{"error":{"code","message","trace_id"}}` envelope, not FastAPI `detail`. JWT language (`en`/`ru`) takes precedence, with Accept-Language/default English and the existing catalog English fallback. MVC binding/format validation keeps current C# 400 ProblemDetails; explicit decoded-key validation uses `VALIDATION_ERROR`/422. No error seeds are added/edited.

| Legacy code(s) | Current code/status |
| --- | --- |
| `RECOVERY_KEY_NOT_FOUND`, `APP_VERSION_NOT_FOUND` | `NOT_FOUND` / 404 |
| `RECOVERY_KEY_ALREADY_EXISTS` | same / 409 (same-payload creation retry remains 200) |
| `DEVICE_INFO_ALREADY_FILED` | `CONFLICT` / 409 |
| `DEVICE_INFO_NOT_FOUND` | `AUTH_REGISTRATION_INCOMPLETE` / 409 |
| `APP_VERSION_IS_NOT_SUPPORTED`, `SESSION_NOT_VERIFIED` | `FORBIDDEN` / 403 |
| `RECENT_SESSION` | `FORBIDDEN` / 403 for recovery update; `CONFLICT` / 409 for too-early renewal |
| `INVALID_SESSION`, `USER_BLOCKED`, `USER_NOT_FOUND` | `UNAUTHORIZED` or `AUTH_INVALID_REFRESH_TOKEN` / 401 for unavailable sessions; `AUTH_USER_BLOCKED` / 403 for current resource reads; existing login checks remain unchanged |
| `INVALID_BASE64`, `INVALID_BINARY_DATA` | MVC 400 or `VALIDATION_ERROR` / 422; never log field contents |
| `INVALID_CODE`, `TOO_MANY_ATTEMPTS`, `CODE_EXPIRED`, `INVALID_LOGIN` | `AUTH_INVALID_CODE`, `AUTH_ATTEMPTS_EXCEEDED`, `AUTH_CODE_EXPIRED` |
| `DEVICE_TRANSFER_NOT_FOUND`, `EXPIRES_QR_WS`, `INVALID_QR_WS` | existing QR `AUTH_CODE_EXPIRED`, `BAD_REQUEST`, `CONFLICT`, `FORBIDDEN` or `SERVICE_UNAVAILABLE` according to actual cause |
| provider `HTTP_ERROR`/`TIMEOUT`, unavailable infrastructure | `SERVICE_UNAVAILABLE` / 503 (including generic fallback if the catalog itself is unavailable) |
| `UNKNOWN_ERROR` | `INTERNAL_ERROR` / 500, with scrubbed server diagnostics |

Legacy `IP_NOT_FOUND`, `YANDEX_NO_PHONE` and phone-normalization errors do not gate the already-reviewed secure provider-ID login: IP is trusted connection metadata, phone is optional, no automatic phone/email account merge occurs. No old insecure behavior is reinstated merely to reproduce an error code.

### Asynchronous execution, primary/replica policy and performance

All migrated database acquisition, queries and transactions use asynchronous Npgsql and propagated cancellation. Services bound migrated operations to 10 seconds (existing linking/QR bounds remain unchanged); audit uses an independent 2-second best-effort deadline. There are no `Task.Run` I/O wrappers, `.Wait()`/task `.Result`, per-request threads, unbounded background tasks or new global locks. Existing singleton pools, Redis multiplexer, HTTP handlers, shard map caching and the signing-key lock are reused. Independent connections can execute concurrently across ASP.NET thread-pool workers/instances; commands sharing a transaction remain sequential. Row locks and existing uniqueness constraints serialize conflicting writes. No transaction is held during external OAuth requests or WebSocket waiting. Audit writes occur after business work, outside its transaction.

`IShardRouter.ExecuteInTransactionAsync` remains the only identity operation path and obtains a **primary** connection with bucket/epoch ownership assertion. Reads of active sessions, blocked/revoked/verified state, recovery material and ownership-sensitive rows cannot safely use a lagging standby. Platform `is_force_update` is a current admission decision, so its version row is read on primary; release notes reuse that same row instead of an extra replica query. Directory ownership reads/writes and event inserts remain primary. Existing `OpenReplicaPreferredConnectionAsync`/`PreferStandby` infrastructure is preserved, but **no migrated operation has a safe reason to bypass primary fencing or duplicate a current read solely to use a replica**. No speculative cache or replication redesign is added.

Bootstrap is one client request. Device initialization is one request. Recovery reads/updates are one request each. Session lifetime renewal uses the existing one refresh request. Authentication retains the already-documented Telegram one-request, Yandex two-request and QR one-WebSocket/one-approval flows. Platform and identity are independent domains: version enforcement is a current point-in-time read, not an atomic policy change across both databases. Fencing, primary selection and the existing application-role permissions are tested against disposable PostgreSQL; physical streaming replication, standby lag, promotion/failover and deployed server configuration are **not** claimed as exercised by these tests.

### Schema limits and required Flutter changes

**No SQL file or database schema/permission/role/index/trigger/function/hash/domain definition was changed.** Tests load the existing directory, identity V1–V5, platform version/error and events definitions into test-owned databases only. Legacy numeric user/session IDs, `registration_sessions.session`, and old bearer credentials are not wire/storage-compatible with current UUID/JWT/hashed-refresh state. This task does not import historical production data or reset existing databases; existing legacy credentials require re-login (any offline data import needs a separately reviewed ID mapping). The schema contains only one current refresh hash: replayable delivery of a lost renewal response or refresh-token history cannot be added transparently without persistence changes. Likewise recovery replacement has no revision/ETag/history column, so the legacy serialized last-writer-wins behavior is retained rather than claiming optimistic conflict detection. No plaintext/key regeneration is used as a workaround.

Update Flutter integration, not the backend's cryptography: change the legacy `ApiConfig` URLs to the table above, store access and refresh credentials separately from the retained P-256 DPoP private key, use `Authorization: DPoP ...`/fresh proof on protected GET/POST/PUT, and parse the current auth/error responses. Keep 4-digit Telegram validation and use the existing bot UUID/thumbprint payload. Keep X25519 separate for the QR frame/envelope flow and retain current Yandex redirect/link intent binding. Initialize device metadata once, call bootstrap once, display `release_notes` on reported changes, and use explicit `renew_session` only when eligible. Save renewed credentials atomically; use ordinary refresh for access JWT expiry.

The legacy Flutter recovery creation flow clears/regenerates its stored master key: **do not reuse that flow for an existing account, recovery-password update, bootstrap, linking or renewal**. Initial registration may generate a client-side key once; updates must wrap the already-held key using `CryptoService.createRecoveryKeyPayload` and PUT it. Server APIs never receive the recovery password/plaintext key or generate a replacement. Preserve the existing Argon2/password wrapper and QR X25519/HKDF/AES-GCM v1 format. There is no full Flutter rewrite in this migration; interactive Flutter secure-storage/scanning and real Yandex consent/login remain deployment smoke checks.

### Migration verification

Run the full solution, not only new tests, with explicit disposable binaries:

```bash
dotnet build back/Messenger.slnx
REDIS_SERVER_BIN=/path/to/redis-server POSTGRES_TEST_BIN=/path/to/postgresql/bin \
  dotnet test back/Messenger.slnx
python back/tests/qr_transfer_contract_test.py
```

`RecoveryMigrationTests`, `SessionLifecycleMigrationTests`, `SessionRenewalMigrationTests`, `UserEventMigrationTests`, `MigrationAvailabilityTests` and `MigrationInventoryTests` add HTTP pipeline tests using the real JWT/DPoP middleware, error catalog/localization, Redis, directory, two identity shards, latest ownership guards, platform versions and events writes. They cover age/trust/expiry, concurrent modifications/renewals, routing/frozen buckets, blocked/revoked sessions, logging privacy and localization. Primary-selection counters and a synthetic unavailable-primary provider test policy/no unsafe replica fallback; a separate test stops **its own** Redis process to test replay infrastructure loss. Audit-failure injection and existing unknown-commit tests are simulations, not physical failover. Yandex HTTP and Telegram transport remain mocked where indicated; no development or production data is reset. The original Telegram/Yandex/QR/linking/refresh/logout suites remain part of the full run. Without test binaries, dependent cases report skips rather than claiming success.

Original migration run at `4694388`: full solution build **0 warnings / 0 errors**; .NET **79 passed, 0 failed, 0 skipped** (73 AuthService, 6 shared infrastructure). The final hardening run below supersedes these .NET counts.

### Final hardening verification

- Temporary PostgreSQL failures now use Npgsql's transient classification; Redis connection/timeouts and routing outages map to existing `SERVICE_UNAVAILABLE`. Business errors, permanent PostgreSQL constraint/permission errors and programming failures are not indiscriminately mapped to 503. SMS, Telegram, Yandex, QR creation, refresh/logout, recovery, linking and device/bootstrap reuse the existing bounded handlers. Database phases have 10-second deadlines (linking 5 seconds), with caller cancellation retained. Redis waits are cancellable/bounded; a Redis command already sent cannot be recalled and may still consume its one-time challenge. No uncertain business commit is retried.
- Recovery creation rechecks session expiry **after** INSERT/unique-conflict waits and again on the idempotent read path. Expiry raises an error inside the transaction so a late insertion rolls back. Retrieval also rechecks before returning data. Replacement retains its existing locked-row/final UPDATE predicate. Regression tests hold real PostgreSQL locks across expiry, including both commit and rollback of a conflicting insertion. Exact payload validation, same-payload idempotency, three-day update restriction and trust policy are unchanged. **Age-based verification is not proof of master key possession.**
- Cached frozen/unavailable routes now permit at most one pre-business refresh, sharing the existing single-flight provider. Both shared refresh and caller wait are bounded to 5 seconds; cancellation of one waiter does not cancel other callers. A still-frozen/unavailable route fails closed. Primary routing, epochs, SQL ownership assertions and the no-retry-after-business boundary are unchanged. Unit tests cover recovered/unrecovered routes and 16 concurrent waiters on the real map provider.
- GeoIP and other audit-context failures degrade to safe metadata instead of failing business work. HTTP success events are written after result execution using the actual status; challenges now produce a single failure event rather than a false 200 success. Exception auditing and fallback middleware distinguish context presence from an attempted audit write. Returned login identifiers are retained, route fallback never logs an arbitrary request path, and QR close-handshake transport failure after delivery does not undo successful delivery. Existing privacy/envelope tests and new throwing-GeoIP/challenge tests pass.

**Audit overhead:** no benchmark or deployment latency/SLO is claimed. Normal HTTP success adds one awaited events-primary INSERT/pool acquisition outside the business transaction, bounded to 2 seconds even if a logger ignores cancellation. Error handling can additionally await up to 2 seconds for catalog lookup and 2 seconds for a server-error insert. QR normally makes three separately bounded lifecycle writes (connected, delivered, disconnected); connected logging occurs before challenge delivery, so an unavailable events database can delay that step by up to 2 seconds. GeoIP remains the existing synchronous local database lookup, with exceptions isolated (no remote lookup or task/thread wrapper). This explicit bounded cost does not justify introducing an unmeasured background queue. Event loss remains possible during outages; audit is not transactional delivery.

**Restricted role verification:** `RestrictedRoleTests` starts a private PostgreSQL server, executes the unmodified `001_create_roles.sql` with disposable random passwords and the existing migrations/permissions. Exact database names `identity_directory_db`, `identity_db`, `platform_db`, `events_db` are essential because permissions dispatch on `current_database()`. Connections log in as `lifeops_auth` (asserted non-superuser/non-createdb/non-createrole/non-bypass-RLS), not an owner or a superuser with an incidental role setting. Verified operations: provider/phone directory creation and activation, identity reads and provider linking, ownership assertions/trigger-guarded user/session creation, session refresh/renewal/logout, recovery create/get/replace, device initialization/bootstrap, version/error catalog reads, user-event and server-error inserts. Only fixture setup/aging uses the owner. No extra grants are issued. Direct `SELECT * FROM bucket_ownership` correctly fails with **42501 insufficient_privilege** while the existing security-definer ownership assertion succeeds. No required operation failed for missing permissions. This uses one canonical identity database for role verification; the existing main suite separately exercises two identity shards. Unix-socket trust authentication is test-only; deployed passwords/TLS/HBA are not validated.

Actual implementation review reconfirmed all 12 legacy HTTP operations and the WebSocket, not just decorators: `routes/auth.py`, `routes/recovery_key.py`, `routes/session.py`, `routes/system.py`, and `ws_routes/auth.py`. The table above remains unchanged. Additional intentional pre-existing differences: legacy Telegram/Yandex login revoked sessions by a caller-supplied device ID; current C# login creates distinct key-bound sessions and does not implicitly revoke other sessions by device ID (explicit current-session logout remains available). Legacy login started unverified and recovery creation could grant trust; C# retains its established initial-session/recovery trust rules, with QR sessions always initially unverified. Legacy cached QR reuse and platform-inferred Yandex redirects are not reintroduced. Flutter must use the documented credential/DPoP, explicit initialization/renewal and existing-key wrapping flows, not rely on these old side effects.

Final .NET run: **92 passed, 0 failed, 0 skipped** (81 AuthService, 11 shared infrastructure); full solution build **0 warnings / 0 errors**. PostgreSQL **18.1** and Redis **7.4.7** are disposable, on private Unix sockets; no existing databases are used. Provider responses remain mocked and fault/unknown-commit injection is not physical failover. Real Yandex consent/login, external Telegram delivery, interactive Flutter, a real GeoIP database, physical replication/failover and production deployment configuration remain unverified. SQL diff from `4694388` and the original migration starting commit is empty; legacy Python/Flutter/bot source and infrastructure definitions remain unchanged.

Final Python regression run: bot **50 passed, 0 failed, 1 skipped** (Xray binary unavailable); offline QR crypto vector **2 passed, 0 failed**; offline Telegram DPoP helper **1 passed, 0 failed**. The external Telegram integration class is explicitly skipped without dedicated-infrastructure isolation opt-in. The bot suite includes real disposable Redis and the actual C# Telegram challenge verifier; it does not contact real Telegram/Yandex accounts or rewrite bot/client code.
