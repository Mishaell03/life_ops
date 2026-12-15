# LifeOps Telegram bot

Small standalone aiogram service. Its only storage is Redis; it never connects to
PostgreSQL, AuthService, shards, object storage or the former Python backend.
It does not create LifeOps users, sessions, tokens or recovery keys. A phone number
is not required. Existing accounts are not merged by phone or Telegram profile.

## Layout

```text
bot.py                          process entrypoint and safe logging
app/core/config.py              environment validation
app/core/redis.py               asynchronous Redis client
app/core/network.py             fail-closed network guard and SOCKS readiness
app/bot/runner.py               polling and connection lifecycle
app/bot/handlers/auth.py        private-chat authorization and menu handlers
app/bot/services/auth.py        deep links, random codes and HMAC
app/bot/repositories/auth.py    Redis keys and atomic Lua operations
app/bot/keyboards/auth.py       existing help/menu keyboards
app/bot/messages.py             user-facing messages
tests/test_auth.py              unit, Redis/Lua/ACL and cross-runtime tests
tests/contract/                 test-only probe of current C# AuthService
```

## Authorization contract

The client creates `https://t.me/BOT_USERNAME?start=PAYLOAD`. `PAYLOAD` is exactly
64 unpadded Base64URL characters encoding `device_uuid.bytes + jwk_thumbprint`:
16 UUID bytes in network order followed by the 32-byte RFC 7638 thumbprint. On .NET,
do not use the legacy mixed-endian `Guid.ToByteArray()` layout. The UUID must be
non-empty; no UUID version restriction is imposed, matching AuthService. Any
16-byte sequence represents a UUID, so an empty UUID is the invalid binary case.
Only public identifiers are present in the link; never include private keys,
phone numbers, passwords, authorization codes or tokens.

Only `/start PAYLOAD` in a private chat with a real Telegram sender can issue a
code. The account ID comes exclusively from `message.from_user.id`. Plain `/start`
shows the greeting, and `/help` and existing inline menus remain available.

The bot writes exactly this hash, compatible with the current C# verifier:

```text
auth:tg:device:{canonical-lowercase-uuid}:{unpadded-base64url-thumbprint}
  telegram_id = positive decimal string
  code_hash   = HEX_UPPER(HMAC_SHA256(secret, UTF8(redis_key + ":" + code)))
  attempts    = 0
  issuance_id = random opaque issuance identifier
```

`issuance_id` reuses the random rate-window member ID and protects delayed delivery
cancellation. It is not part of the HMAC or client request; the C# verifier ignores
this additional field and consumes the challenge using its existing contract.

Codes use `secrets.randbelow(10_000)` formatted as four digits, including leading
zeroes. Plaintext codes exist only briefly in process memory and the outgoing
Telegram message, never in Redis or logs. Messages containing codes allow copying
and include a “Скопировать код” clipboard button. `AUTH_TELEGRAM_HMAC_KEY` is a Base64-encoded random 32-byte
secret, identical in this bot and AuthService, separate from all SMS/other keys.

A single Lua script checks and commits issuance atomically:

| Record | TTL / policy |
| --- | --- |
| Challenge hash | 300 seconds; never overwrite an active challenge |
| `auth:tg:cooldown:device:{device_id}` | 60 seconds, regardless of thumbprint/account |
| `auth:tg:cooldown:account:{telegram_id}` | 60 seconds across devices |
| `auth:tg:rate:device:{device_id}` | At most 5 issues in any rolling 3600 seconds |
| `auth:tg:rate:account:{telegram_id}` | At most 5 issues in any rolling 3600 seconds |

Rate keys are small sorted sets containing issuance timestamps and random opaque
members, not codes or code hashes. Redis server time is authoritative. Both rate
keys expire 3600 seconds after the last successful issue. Rejections do not extend
the cooldown or add issues. All bot keys use `auth:tg:`; environment separation
requires separate infrastructure, not key prefixes or alternate business logic.

The client submits the code to `POST /auth/telegram` with its DPoP proof. AuthService
verifies that proof before accessing the challenge, atomically consumes it, resolves
the provider identity, creates the user without a phone if necessary, and runs its
existing session/JWT/recovery-key flow. The bot does not authenticate possession
of the DPoP private key; only AuthService does that.

### Delivery failures and retries

Explicit Telegram rejections (bad request, forbidden/not found/unauthorized,
payload too large or rate limiting) trigger a second Lua script that deletes the
challenge only if its unique issuance ID and Telegram ID still match. A delayed
cancellation cannot delete a later issuance, even if its four-digit code is identical.
Cooldowns and hourly quotas are **not refunded**.

Network timeouts, server failures and unknown API errors are ambiguous: Telegram
may already have delivered the code. Their challenges remain usable until consumed
or expired, and the user is told to use a received code or wait for expiry before
requesting another. Existing plaintext codes cannot be recovered or resent. If
cancellation cannot reach Redis, or the process crashes mid-delivery, the challenge
also remains until consumption or its 300-second expiry.

## Configuration

Python 3.12 or 3.13 is supported (the image uses 3.13). The retained aiogram version's
Pydantic dependency does not support Python 3.14; use a supported interpreter.
Copy `.env.example` to `.env` **only if no `.env` exists**. The service loads only
its own file; explicitly supplied process variables have precedence.

| Variable | Required / default |
| --- | --- |
| `BOT_TOKEN` | Required Telegram bot token |
| `AUTH_TELEGRAM_HMAC_KEY` | Required shared Base64 32-byte secret |
| `BOT_REDIS_PASSWORD` | Required dedicated ACL password; not the default Redis password |
| `BOT_REDIS_USERNAME` | `lifeops_telegram`; must not be `default` |
| `REDIS_HOST` | `localhost` (Compose supplies `redis`) |
| `REDIS_PORT` | `6379` |
| `REDIS_DB` | `0`; must match AuthService's database |
| `REDIS_SSL` | `false`; set `true` for a TLS-enabled external Redis |
| `BOT_USE_PROXY` | Required literal `true` or `false`; missing/invalid values abort startup |
| `BOT_REQUEST_TIMEOUT_SECONDS` | `30`, accepted range 3–60 seconds |

No database, MinIO, fixed-code or environment-mode settings are used. TTL and
issuance limits are protocol constants, not environment-specific overrides.

### Redis ACL

`back/infra/redis/start.sh` generates a private runtime ACL file with password
hashes. The default Redis user retains its existing password/full-access behavior
for other services. `lifeops_telegram` is enabled only when the separate
`BOT_REDIS_PASSWORD` is configured; equal default/bot passwords are rejected.
The bot container receives no default Redis password.

For externally managed Redis 7.4+, provision the dedicated user with key pattern
`~auth:tg:*`, no channel access and this command allowlist:

```text
-@all +ping +select +client|setinfo +eval +exists +ttl +pttl +time
+zremrangebyscore +zcard +zrange +zadd +hset +expire +set +hget +del
```

Provision credentials securely out of band; never place real passwords in this
file or shell history. Lua needs permission for **both EVAL and each command it
calls**. The tests verify direct and Lua access to unrelated keys is denied,
including SMS, DPoP replay protection and administrative commands. Redis Cluster
is not supported by this multi-key Lua contract: keys must share one Redis server.

### Run locally

From `back/services/bot_service/`, with the ACL already provisioned and
`BOT_USE_PROXY=false` explicitly configured (proxy mode requires Compose isolation):

```bash
python3.13 -m venv .venv
.venv/bin/python -m pip install -r requirements.txt
.venv/bin/python bot.py
```

Redis availability is checked at startup. Later Redis failures return a generic
temporary-unavailability message; they never issue a code without a challenge.
Redis and Telegram sessions are closed on shutdown. Only one polling instance
may use a given bot token.

### Run with Compose

Set `BOT_TOKEN`, `BOT_REDIS_PASSWORD`, `AUTH_TELEGRAM_HMAC_KEY` and the existing
`REDIS_PASSWORD` in `back/.env` (plus existing Compose configuration variables).
Set the same HMAC key in AuthService's environment. Choose only `BOT_USE_PROXY`:

```dotenv
BOT_USE_PROXY=true
```

The proxy endpoint is fixed internally at `socks5://xray:10808`. From `back/`, with
`BOT_USE_PROXY=true`, explicitly start Xray alongside the bot:

```bash
docker compose --profile bot config --quiet
docker compose --profile bot up -d --build xray bot_service
```

Everything is in `compose.yaml`; existing local/sharding/production overrides and
the `bot` profile continue to work. Compose interpolates the bot's network reference
as `bot-${BOT_USE_PROXY:-true}`. No extra launcher, Make target or mode override is
used. An unset mode does not block unrelated services: only the network reference
defaults to the isolated network. The bot itself receives an empty mode and rejects
startup. Direct access is never silently selected.

For `BOT_USE_PROXY=false`, start only the bot (Redis is its only dependency):

```bash
docker compose --profile bot up -d --build bot_service
```

Direct mode needs neither Xray nor its private configuration. An already-running
Xray may remain running but is not used. Unqualified `--profile bot up` starts all
profile services, including Xray; use the named-service commands above.

After changing `BOT_USE_PROXY`, stop the previous bot before bringing it up again:

```bash
docker compose --profile bot stop bot_service
# Proxy mode; omit xray in direct mode.
docker compose --profile bot up -d --build xray bot_service
```

This avoids leaving a previously running direct instance alive if a dependency
fails during the switch. Compose recreates the bot for changed environment/network
settings. Missing/invalid mode values fail validation or application startup.
The existing isolated bridge gateway option requires Docker Engine 28+ to prevent
access to host-bound ports; no Compose 2.24.4-specific features remain.

The bot never joins `data-net`, including when the local override makes that
network external. `bot-redis` is internal with an isolated gateway and contains only
Redis and the bot. Proxy mode adds only the internal `bot-true` network; Xray also
joins its own `xray-egress`. Direct mode instead adds the bot-only `bot-false`.
Redis retains its existing `data-net` connectivity and ACL unchanged. Adding its
new network may recreate Redis once and briefly interrupt clients; volumes are
preserved. No PostgreSQL/MinIO dependency or shared network is added to the bot.

The bot has IPv6 disabled and all capabilities dropped in both modes. In proxy
mode it has only internal networks: Docker resolves service names but does not
forward queries to host DNS without an external endpoint. Aiogram uses `rdns=True`,
so Telegram hostnames are resolved through SOCKS. Direct mode uses Docker's normal
DNS forwarding and IPv4 internet connectivity. No special DNS override is needed.
The proxy-mode guard checks interface count, absence of default IPv4/IPv6 routes,
disabled IPv6 and the Docker resolver, without parsing version-specific resolver
comments. No Docker socket is mounted into the bot.

All Bot API calls and file transfers use the same configured Aiogram session.
Redis stays direct on the internal network. If Xray or all remote proxies fail,
there is no direct session fallback: connection retries keep using SOCKS5. The
existing Xray balancer and its blackhole fallback are preserved. A SOCKS handshake
checks listener readiness before Telegram startup; unavailable listeners/upstreams
are retried without a direct fallback. No extra API, healthcheck configuration or
readiness file is needed. A ready listener does not prove a remote proxy is healthy.

See [Xray infrastructure](../../infra/xray/README.md) for private configuration,
image pinning, network diagrams and operational checks. The bot image remains
non-root and excludes `.env`, tests and Xray configuration from its build context.

## Tests

From `back/services/bot_service/`, with dependencies installed:

```bash
REDIS_SERVER_BIN=/path/to/redis-server .venv/bin/python -m unittest discover -s tests -v
```

The tests start their own Redis 7.4+ on a temporary Unix socket, with persistence
disabled. They **never connect to an existing Redis instance**. If no Redis binary
is available those integration tests are explicitly skipped. Cross-runtime tests
require .NET 10; they compare Python's HMAC with the actual current C# service and
verify the actual C# verifier consumes a bot-produced challenge only once. Unit
tests mock Telegram delivery; they do not call the Telegram network.

Set `XRAY_BIN=/path/to/xray` to also test the real SOCKS listener
and local process outage. Compose topology tests use synthetic credentials and
need only the Compose CLI, not a daemon. The previous authorization tests remain.

Compose tests also check network selection, isolated internal networks, unchanged
Redis connectivity, private configuration mounts, absence of published proxy ports,
configuration loading without a bot mode, and the bot's rejection of missing/invalid
mode values. The bot has no Xray startup dependency. These tests do not prove live Docker network
isolation or successful Telegram delivery; those require daemon access and working
remote proxies. No test deletes existing volumes or database records.

The complete HTTP/database cycle is prepared in
`back/tests/telegram_auth_smoke_test.py`, test
`test_bot_handler_to_authservice_recovery_refresh_logout`. Install that script's
test-only dependencies (`requests`, `cryptography`, `psycopg[binary]`) and supply its
documented isolated AuthService/Redis/PostgreSQL settings. Also set
`AUTH_SMOKE_BOT_REDIS_URL` to the **same test Redis database**, using the restricted
bot ACL credentials. Run from the repository root:

```bash
python back/tests/telegram_auth_smoke_test.py \
  TelegramAuthSmokeTest.test_bot_handler_to_authservice_recovery_refresh_logout
```

That scenario uses the real bot handler/service/repository and real AuthService
HTTP, Redis and PostgreSQL. Only Telegram transport is mocked. It verifies a
phone-less account, recovery creation/retrieval, re-login without duplicates,
internal verification state, JWT refresh and logout. It expires only its own
cooldowns to avoid waiting and never deletes database rows. Run exclusively with
`TELEGRAM_SMOKE_ISOLATED=1` and dedicated test infrastructure. A real BotFather
token and manual Telegram/client interaction are still needed to verify live
delivery end to end; no test claims otherwise.
