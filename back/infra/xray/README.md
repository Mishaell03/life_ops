# Telegram bot Xray proxy

Everything is configured in `back/compose.yaml`, using the existing `bot` profile
and the official `ghcr.io/xtls/xray-core:26.11.9` image. There are no extra Compose
files, launcher scripts, Make targets, custom images or privileged containers.

## Configuration and launch

Keep the existing private `config.json`. Its SOCKS5 inbound listens on
`0.0.0.0:10808`; its proxy pool, observatory and blackhole fallback are unchanged.
An unused `freedom` outbound must not become selectable for the SOCKS inbound.
The tests check the example and, when available, the private file without printing
its values. `config_example.json` contains only placeholders, not usable credentials.

Set the normal bot/Redis secrets in `back/.env`, plus:

```dotenv
BOT_USE_PROXY=true
```

From `back/`, with the existing `COMPOSE_FILE` selection:

```bash
docker compose --profile bot config --quiet
docker compose --profile bot up -d --build xray bot_service
```

The SOCKS endpoint is fixed internally at `socks5://xray:10808`; only `BOT_USE_PROXY`
is configurable. Compose chooses `bot-${BOT_USE_PROXY:-true}`. When the flag is
missing/empty, configuration loading for unrelated infrastructure still succeeds,
the network defaults to isolated, and the bot rejects the empty mode at startup.
Invalid non-empty values are also rejected; no implicit direct mode is selected.

For direct access, set `BOT_USE_PROXY=false` and omit Xray from the command:

```bash
docker compose --profile bot up -d --build bot_service
```

Only Redis is a bot dependency. Direct mode does not need Xray or its private file.
An existing Xray instance may keep running unused. Avoid unqualified `--profile bot
up` in direct mode if Xray is not available, since that selects all profile services.

For mode changes, stop the old bot first, then repeat `up`:

```bash
docker compose --profile bot stop bot_service
# Proxy mode; omit xray in direct mode.
docker compose --profile bot up -d --build xray bot_service
```

This prevents a failed dependency startup from leaving the old direct instance
running. No command removes volumes, databases or Redis records. Adding Redis's
dedicated bot network may recreate Redis once and briefly interrupt clients.

## Networks and fail-closed behavior

```text
Both modes:  bot ── bot-redis [internal, isolated] ── Redis ── data-net
true:        bot ── bot-true  [internal, isolated] ── Xray ── xray-egress ─ Internet
false:       bot ── bot-false [external] ─ Internet
```

The bot never joins `data-net`, `igress-net` or `xray-egress`. PostgreSQL and MinIO
do not share its networks. Redis ACL still limits the bot to `auth:tg:*`.
Neither SOCKS nor HTTP ports are published on the host. Capabilities are dropped,
privilege escalation is prohibited, and IPv6 is disabled in the bot namespace.

Internal networks use `gateway_mode_ipv4: isolated` to avoid exposing services
bound to the host's bridge gateway. That option is why Docker Engine 28+ remains
necessary; no newer Compose feature such as `!override` is used. Do not manually
attach extra networks to a running bot or weaken these network options.

In proxy mode the bot has no external endpoint/default route. Docker's embedded
resolver resolves service names without forwarding queries to host DNS on these
internal-only networks. Aiogram resolves Telegram names remotely through SOCKS
(`rdns=True`). Direct mode gets ordinary Docker DNS and IPv4 internet connectivity.
The existing small startup guard rejects extra interfaces, default routes, enabled
IPv6 or a non-Docker resolver; it does not depend on resolver comment formatting.

There is no Xray startup dependency or separate health API. Start Xray explicitly
for proxy mode; the existing SOCKS handshake and Telegram retries handle listener/upstream readiness. If Xray
or all upstream proxies fail, the bot keeps retrying through SOCKS; it never creates
a direct fallback session. Recovery uses the same configured transport.

## Private files and tests

The real `config.json` is ignored by Git and root/backend Docker build contexts;
the bot's build context cannot contain it. It is mounted read-only with automatic
source-path creation disabled, never copied into an image. The official image runs
as UID/GID 65532, so the file must be readable by that user. Apply the appropriate
host SELinux labeling policy if needed, rather than disabling container security.
Never print the real file or include it in reports. No readiness overlay/API is used.

See `services/bot_service/tests/test_proxy.py` for Compose validation in both modes,
strict mode parsing, network isolation guards, remote DNS, fail-closed retries and
the optional disposable Xray listener test (`XRAY_BIN`). These tests do not require
or mutate existing Redis/user data. Live Docker isolation, real Telegram delivery
and remote-proxy recovery still require daemon access and working infrastructure.
