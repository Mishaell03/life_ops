import asyncio
import base64
import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import AsyncMock, patch

from aiogram.client.session.aiohttp import AiohttpSession

from app.bot.runner import run_bot
from app.core.config import BotConfig
from app.core.network import ensure_proxy_isolation, wait_for_socks


BACK_DIR = Path(__file__).resolve().parents[3]


class ProxyConfigTests(unittest.TestCase):
    def environment(self):
        return {"BOT_TOKEN": "123:synthetic", "BOT_REDIS_PASSWORD": "synthetic-password",
                "AUTH_TELEGRAM_HMAC_KEY": base64.b64encode(bytes(range(32))).decode()}

    def test_strict_required_boolean(self):
        with patch("app.core.config.load_dotenv"), patch.dict(os.environ, self.environment(), clear=True):
            for value in (None, "", "True", "FALSE", "1", "0", "yes", " false "):
                with patch.dict(os.environ, {} if value is None else {"BOT_USE_PROXY": value}):
                    with self.assertRaisesRegex(ValueError, "BOT_USE_PROXY"):
                        BotConfig.from_env()
            with patch.dict(os.environ, {"BOT_USE_PROXY": "false"}):
                self.assertFalse(BotConfig.from_env().use_proxy)
            with patch.dict(os.environ, {"BOT_USE_PROXY": "true"}):
                self.assertTrue(BotConfig.from_env().use_proxy)

    def test_xray_configuration_has_no_direct_socks_fallback(self):
        # Also check the private config when present, without printing its values.
        for name in ("config_example.json", "config.json"):
            path = BACK_DIR / "infra/xray" / name
            if not path.exists():
                continue
            config = json.loads(path.read_text())
            inbound = next(i for i in config["inbounds"] if i.get("tag") == "socks")
            self.assertTrue(inbound.get("protocol") == "socks" and inbound.get("listen") == "0.0.0.0"
                            and inbound.get("port") == 10808)
            rule = config["routing"]["rules"][0]
            self.assertTrue(set(rule) == {"type", "inboundTag", "balancerTag"} and "socks" in rule["inboundTag"])
            balancer = next(b for b in config["routing"]["balancers"] if b["tag"] == rule["balancerTag"])
            outbounds = {o["tag"]: o for o in config["outbounds"]}
            self.assertTrue(outbounds[balancer["fallbackTag"]]["protocol"] == "blackhole")
            selected = [o for tag, o in outbounds.items() if any(tag.startswith(p) for p in balancer["selector"])]
            self.assertTrue(bool(selected) and all(o["protocol"] in ("vless", "vmess", "trojan", "shadowsocks")
                                                   for o in selected))
            self.assertFalse(any(o.get("proxySettings") or o.get("streamSettings", {}).get("sockopt", {}).get("dialerProxy")
                                 for o in selected))

    def test_real_config_git_and_build_context_exclusions(self):
        root = BACK_DIR.parent
        path = "back/infra/xray/config.json"
        self.assertEqual(subprocess.run(["git", "check-ignore", "--quiet", path], cwd=root).returncode, 0)
        self.assertNotEqual(subprocess.run(["git", "ls-files", "--error-unmatch", path], cwd=root,
                                          capture_output=True).returncode, 0)
        self.assertIn(path, (root / ".dockerignore").read_text())
        self.assertIn("infra/xray/config.json", (BACK_DIR / ".dockerignore").read_text())
        self.assertIn("**/config.json", (BACK_DIR / "services/bot_service/.dockerignore").read_text())
        self.assertFalse((BACK_DIR / "infra/xray/config.json").is_relative_to(BACK_DIR / "services/bot_service"))

    def test_example_has_only_placeholder_credentials(self):
        config = json.loads((BACK_DIR / "infra/xray/config_example.json").read_text())
        for outbound in config["outbounds"]:
            if outbound["protocol"] == "blackhole":
                continue
            remote = outbound["settings"]["vnext"][0]
            self.assertTrue(remote["address"].endswith(".example.invalid"))
            self.assertTrue(remote["users"][0]["id"].startswith("YOUR_"))
            settings = outbound["streamSettings"]["realitySettings"]
            self.assertTrue(settings["serverName"].endswith(".example.invalid"))
            self.assertTrue(settings["publicKey"].startswith("YOUR_"))
            self.assertTrue(settings["shortId"].startswith("YOUR_"))


class IsolationGuardTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        for interface in ("eth0", "eth1"):
            (self.root / "sys/class/net" / interface).mkdir(parents=True)
        self.write("proc/net/route", "Iface Destination Gateway Flags RefCnt Use Metric Mask MTU Window IRTT\n")
        self.write("proc/net/ipv6_route", "")
        for interface in ("all", "default", "eth0", "eth1"):
            self.write(f"proc/sys/net/ipv6/conf/{interface}/disable_ipv6", "1\n")
        self.write("etc/resolv.conf", "nameserver 127.0.0.11\n# ExtServers: [127.0.0.1]\n")
        self.paths = patch("app.core.network.Path", side_effect=lambda path: self.root / path.lstrip("/"))
        self.paths.start()
        self.addCleanup(self.paths.stop)

    def write(self, name, value):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(value)

    def test_correct_isolation(self):
        ensure_proxy_isolation()

    def test_ipv4_default_route_rejected(self):
        self.write("proc/net/route", "header\neth0 00000000 010000AC 0003 0 0 0 00000000 0 0 0\n")
        with self.assertRaises(ValueError):
            ensure_proxy_isolation()

    def test_ipv6_default_route_rejected(self):
        self.write("proc/net/ipv6_route", "0" * 32 + " 00 " + "0" * 32 + " 00 " + "0" * 32 + " 0 0 0 1 eth0\n")
        with self.assertRaises(ValueError):
            ensure_proxy_isolation()

    def test_enabled_ipv6_rejected(self):
        self.write("proc/sys/net/ipv6/conf/all/disable_ipv6", "0\n")
        with self.assertRaises(ValueError):
            ensure_proxy_isolation()

    def test_extra_network_rejected(self):
        (self.root / "sys/class/net/eth2").mkdir()
        with self.assertRaises(ValueError):
            ensure_proxy_isolation()

    def test_non_docker_dns_rejected(self):
        for resolver in ("nameserver 8.8.8.8\n", "nameserver 127.0.0.1\n", ""):
            self.write("etc/resolv.conf", resolver)
            with self.assertRaises(ValueError):
                ensure_proxy_isolation()

    def test_docker_resolver_does_not_require_version_specific_comments(self):
        self.write("etc/resolv.conf", "nameserver 127.0.0.11\n")
        ensure_proxy_isolation()


class ProxyTransportTests(unittest.IsolatedAsyncioTestCase):
    async def test_direct_mode_does_not_use_proxy(self):
        config = BotConfig("123:synthetic", bytes(range(32)), "synthetic-password",
                           use_proxy=False)
        client = SimpleNamespace(ping=AsyncMock(), aclose=AsyncMock())
        session = SimpleNamespace(close=AsyncMock())
        bot = SimpleNamespace(session=session, delete_webhook=AsyncMock())
        with patch("app.bot.runner.build_redis", return_value=client), \
                patch("app.bot.runner.AiohttpSession", return_value=session) as factory, \
                patch("app.bot.runner.wait_for_socks") as socks, \
                patch("app.bot.runner.Bot", return_value=bot), \
                patch("app.bot.runner.Dispatcher") as dispatcher:
            dispatcher.return_value.start_polling = AsyncMock()
            await run_bot(config)
        self.assertIsNone(factory.call_args.kwargs["proxy"])
        socks.assert_not_called()

    async def test_aiogram_uses_remote_dns(self):
        session = AiohttpSession(proxy="socks5://xray:10808")
        try:
            self.assertTrue(session._connector_init["rdns"])
            self.assertEqual(session._connector_init["host"], "xray")
            self.assertEqual(session._connector_init["port"], 10808)
        finally:
            await session.close()

    async def test_aiogram_http_request_through_socks_with_remote_dns(self):
        # Exercise the actual aiohttp connector, not just its constructor/options.
        targets = []

        async def socks_server(reader, writer):
            try:
                async with asyncio.timeout(5):
                    version, count = await reader.readexactly(2)
                    methods = await reader.readexactly(count)
                    if version != 5 or 0 not in methods:
                        return
                    writer.write(b"\x05\x00")
                    await writer.drain()
                    request = await reader.readexactly(4)
                    if request != b"\x05\x01\x00\x03":
                        return
                    length = (await reader.readexactly(1))[0]
                    host = (await reader.readexactly(length)).decode("ascii")
                    port = int.from_bytes(await reader.readexactly(2), "big")
                    targets.append((host, port))
                    writer.write(b"\x05\x00\x00\x01\x7f\x00\x00\x01\x00\x50")
                    await writer.drain()
                    await reader.readuntil(b"\r\n\r\n")
                    writer.write(b"HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK")
                    await writer.drain()
            except (OSError, asyncio.IncompleteReadError, TimeoutError):
                pass
            finally:
                writer.close()
                await writer.wait_closed()

        server = await asyncio.start_server(socks_server, "127.0.0.1", 0)
        port = server.sockets[0].getsockname()[1]
        session = AiohttpSession(proxy=f"socks5://127.0.0.1:{port}", timeout=5)
        try:
            client = await session.create_session()
            async with client.get("http://telegram.example.invalid/") as response:
                self.assertEqual(response.status, 200)
                self.assertEqual(await response.text(), "OK")
            self.assertEqual(targets, [("telegram.example.invalid", 80)])
        finally:
            await session.close()
            server.close()
            await server.wait_closed()

    async def test_proxy_failure_retries_without_direct_fallback(self):
        config = BotConfig("123:synthetic", bytes(range(32)), "synthetic-password",
                           use_proxy=True)
        client = SimpleNamespace(ping=AsyncMock(), aclose=AsyncMock())
        session = SimpleNamespace(close=AsyncMock())
        bot = SimpleNamespace(session=session, delete_webhook=AsyncMock())
        with patch("app.bot.runner.ensure_proxy_isolation"), \
                patch("app.bot.runner.wait_for_socks", new=AsyncMock(side_effect=[OSError(), None])), \
                patch("app.bot.runner.asyncio.sleep", new=AsyncMock()), \
                patch("app.bot.runner.build_redis", return_value=client), \
                patch("app.bot.runner.AiohttpSession", return_value=session) as factory, \
                patch("app.bot.runner.Bot", return_value=bot), \
                patch("app.bot.runner.Dispatcher") as dispatcher:
            dispatcher.return_value.start_polling = AsyncMock()
            await run_bot(config)
        self.assertEqual(factory.call_count, 2)
        self.assertTrue(all(call.kwargs["proxy"] == "socks5://xray:10808" for call in factory.call_args_list))
        self.assertEqual(session.close.await_count, 2)
        client.aclose.assert_awaited_once()

    async def test_wrong_compose_fails_before_network_operations(self):
        config = BotConfig("123:synthetic", bytes(range(32)), "synthetic-password", use_proxy=True)
        with patch("app.bot.runner.ensure_proxy_isolation", side_effect=ValueError()), \
                patch("app.bot.runner.build_redis") as redis:
            with self.assertRaises(ValueError):
                await run_bot(config)
            redis.assert_not_called()


@unittest.skipUnless(shutil.which("docker"), "Docker Compose CLI is required (no daemon needed)")
class ComposeTests(unittest.TestCase):
    def compose_config(self, files, mode, profiles=("bot",), services=()):
        environment = {**os.environ, "DB_PASSWORD": "synthetic", "SHARD_MANAGER_PASSWORD": "synthetic",
                       "DATABASES": "identity_db", "WG_BIND_IP": "127.0.0.1"}
        environment.pop("COMPOSE_PROFILES", None)
        environment.pop("BOT_USE_PROXY", None)
        if mode is not None:
            environment["BOT_USE_PROXY"] = mode
        command = ["docker", "compose", "--env-file", "/dev/null"]
        for file in files:
            command += ["-f", file]
        for profile in profiles:
            command += ["--profile", profile]
        return subprocess.run(command + ["config", "--format", "json", *services],
                              cwd=BACK_DIR, env=environment, capture_output=True, text=True, timeout=30)

    def test_both_modes_with_local_sharding_and_production_overrides(self):
        for files in (("compose.yaml", "compose.override.yaml", "compose.sharding.yaml"),
                      ("compose.yaml", "compose.prod.yaml")):
            for mode in ("true", "false"):
                result = self.compose_config(files, mode)
                self.assertEqual(result.returncode, 0, "Compose validation failed")
                config = json.loads(result.stdout)
                bot = config["services"]["bot_service"]
                self.assertEqual(set(bot["networks"]), {"bot-redis", f"bot-{mode}"})
                self.assertIn("bot", bot["profiles"])
                self.assertIn("ALL", bot["cap_drop"])
                self.assertEqual(bot["sysctls"]["net.ipv6.conf.all.disable_ipv6"], "1")
                self.assertEqual(bot["environment"]["BOT_USE_PROXY"], mode)
                self.assertEqual(set(bot["depends_on"]), {"redis"})
                self.assertEqual(config["networks"][f"bot-{mode}"].get("internal", False), mode == "true")
                for network in ("bot-redis", "bot-true"):
                    settings = config["networks"][network]
                    self.assertTrue(settings["internal"])
                    self.assertFalse(settings.get("enable_ipv6"))
                    self.assertEqual(settings["driver_opts"]["com.docker.network.bridge.gateway_mode_ipv4"], "isolated")
                xray = config["services"]["xray"]
                self.assertEqual(set(xray["networks"]), {"bot-true", "xray-egress"})
                self.assertFalse(xray.get("ports"))
                self.assertEqual(xray["image"], "ghcr.io/xtls/xray-core:26.11.9")
                self.assertEqual(len(xray["volumes"]), 1)
                self.assertTrue(xray["volumes"][0]["read_only"])
                self.assertEqual(xray["volumes"][0]["source"], str(BACK_DIR / "infra/xray/config.json"))
                self.assertEqual(set(config["services"]["redis"]["networks"]), {"data-net", "bot-redis"})
                for service, definition in config["services"].items():
                    if service not in ("redis", "bot_service", "xray"):
                        self.assertFalse(set(definition.get("networks", {})) & {"bot-redis", "bot-true", "bot-false"})

    def test_missing_mode_does_not_block_main_infrastructure(self):
        for profiles in ((), ("tools",)):
            for mode in (None, ""):
                result = self.compose_config(("compose.yaml", "compose.override.yaml", "compose.sharding.yaml"),
                                             mode, profiles=profiles)
                self.assertEqual(result.returncode, 0, "Unrelated infrastructure must not require the bot mode")
                services = json.loads(result.stdout)["services"]
                self.assertTrue({"postgres", "redis", "minio", "minio_init"} <= set(services))
                if profiles:
                    self.assertIn("flyway", services)

    def test_direct_bot_service_selection_does_not_select_xray(self):
        result = self.compose_config(("compose.yaml",), "false", services=("bot_service",))
        self.assertEqual(result.returncode, 0, "Direct bot configuration must not require Xray")
        services = json.loads(result.stdout)["services"]
        self.assertIn("bot_service", services)
        self.assertNotIn("xray", services)
        self.assertEqual(set(services["bot_service"]["depends_on"]), {"redis"})

    def test_missing_mode_selects_isolated_network_but_stays_invalid_for_bot(self):
        for mode in (None, ""):
            result = self.compose_config(("compose.yaml",), mode)
            self.assertEqual(result.returncode, 0, "Compose must allow an unset bot mode")
            config = json.loads(result.stdout)
            bot = config["services"]["bot_service"]
            self.assertEqual(set(bot["networks"]), {"bot-redis", "bot-true"})
            self.assertTrue(config["networks"]["bot-true"]["internal"])
            self.assertEqual(bot["environment"]["BOT_USE_PROXY"], "")
            with patch("app.core.config.load_dotenv"), patch.dict(os.environ, bot["environment"], clear=True):
                with self.assertRaisesRegex(ValueError, "BOT_USE_PROXY"):
                    BotConfig.from_env()

    def test_invalid_nonempty_modes_rejected_by_compose(self):
        for mode in ("True", "1", "typo"):
            self.assertNotEqual(self.compose_config(("compose.yaml",), mode).returncode, 0)


@unittest.skipUnless(os.environ.get("XRAY_BIN"), "Set XRAY_BIN to test the real SOCKS listener")
class XrayListenerTests(unittest.IsolatedAsyncioTestCase):
    async def test_real_binary_listener_and_outage(self):
        def free_port():
            with socket.socket() as sock:
                sock.bind(("127.0.0.1", 0))
                return sock.getsockname()[1]

        socks_port = free_port()
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "config.json"
            path.write_text(json.dumps({
                "log": {"loglevel": "none"},
                "inbounds": [{"listen": "127.0.0.1", "port": socks_port, "protocol": "socks",
                              "settings": {"auth": "noauth"}}],
                "outbounds": [{"protocol": "blackhole"}],
            }))
            process = subprocess.Popen([os.environ["XRAY_BIN"], "run", "-config", str(path)],
                                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            try:
                for _ in range(50):
                    try:
                        await wait_for_socks("127.0.0.1", socks_port)
                        break
                    except OSError:
                        await asyncio.sleep(0.05)
                else:
                    self.fail("Disposable Xray SOCKS listener did not become ready")
            finally:
                process.terminate()
                await asyncio.to_thread(process.wait, 5)
            with self.assertRaises(OSError):
                await wait_for_socks("127.0.0.1", socks_port)


if __name__ == "__main__":
    unittest.main(verbosity=2)
