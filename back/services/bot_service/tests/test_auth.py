import asyncio
import base64
import json
import logging
import os
from pathlib import Path
import secrets
import shutil
import subprocess
import tempfile
import time
from types import SimpleNamespace
import unittest
from unittest.mock import AsyncMock, patch
from uuid import UUID, uuid4

from aiogram.enums import ChatType
from aiogram.exceptions import (
    TelegramAPIError, TelegramBadRequest, TelegramEntityTooLarge, TelegramForbiddenError,
    TelegramNetworkError, TelegramRetryAfter, TelegramServerError,
)
from aiogram.methods import SendMessage
from redis import Redis as SyncRedis
from redis.asyncio import Redis
from redis.exceptions import ConnectionError, ResponseError

from app.bot.handlers.auth import handle_start
from app.bot.messages import welcome
from app.bot.repositories.auth import AuthRepository, challenge_key, issuance_keys
from app.bot.runner import run_bot
from app.bot.services.auth import (
    AuthCodeResult, AuthService, ServiceError, ValidationError, decode_payload, generate_code, hash_code,
)
from app.core.config import BotConfig
from bot import ExternalErrorFilter


SERVICE_DIR = Path(__file__).resolve().parents[1]
BACK_DIR = SERVICE_DIR.parents[1]
TEST_HMAC_KEY = bytes(range(32))


def payload(device_id=None, thumbprint=None):
    raw = (device_id or uuid4()).bytes + (thumbprint or secrets.token_bytes(32))
    return base64.urlsafe_b64encode(raw).decode().rstrip("=")


class ContractTests(unittest.TestCase):
    def test_payload_network_byte_order(self):
        device = UUID("019b1234-1234-7123-8123-123456789abc")
        thumbprint = bytes(range(32))
        encoded = payload(device, thumbprint)
        self.assertEqual(len(encoded), 64)
        result = decode_payload(encoded)
        self.assertEqual(result.device_id, str(device))
        self.assertEqual(result.thumbprint, base64.urlsafe_b64encode(thumbprint).decode().rstrip("="))
        self.assertEqual(challenge_key(result.device_id, result.thumbprint),
                         f"auth:tg:device:{device}:{result.thumbprint}")

    def test_invalid_payloads(self):
        valid = payload()
        for value in (None, "", valid[:-1], valid + "A", valid + "=", "+" + valid[1:],
                      "/" + valid[1:], "é" + valid[1:], valid[:-1] + "\n", payload(UUID(int=0))):
            with self.subTest(value_type=type(value).__name__):
                with self.assertRaises(ValidationError):
                    decode_payload(value)

    def test_code_uses_secrets_and_four_digits(self):
        for number, expected in ((0, "0000"), (42, "0042"), (9999, "9999")):
            with patch("app.bot.services.auth.secrets.randbelow", return_value=number) as random:
                self.assertEqual(generate_code(), expected)
                random.assert_called_once_with(10_000)
        for _ in range(100):
            self.assertRegex(generate_code(), r"^[0-9]{4}$")

    @unittest.skipUnless(shutil.which("dotnet"), ".NET SDK is required for the cross-runtime contract test")
    def test_hmac_matches_current_csharp_authservice(self):
        target = decode_payload(payload(UUID("019b1234-1234-7123-8123-123456789abc"), bytes(range(32))))
        key = challenge_key(target.device_id, target.thumbprint)
        result = subprocess.run(
            ["dotnet", "run", "--project", str(SERVICE_DIR / "tests/contract/TelegramContract.csproj"),
             "--verbosity", "quiet"],
            input=json.dumps({"device_id": target.device_id, "thumbprint": base64.b64encode(bytes(range(32))).decode(),
                              "secret": base64.b64encode(TEST_HMAC_KEY).decode(), "code": "0042"}),
            capture_output=True, text=True, timeout=120,
        )
        self.assertEqual(result.returncode, 0, "C# contract probe failed")
        self.assertEqual(result.stdout.strip().splitlines()[-1], hash_code(TEST_HMAC_KEY, key, "0042"))

    def test_configuration_rejects_bad_secrets_and_default_user(self):
        environment = {"BOT_TOKEN": "123:synthetic", "BOT_REDIS_PASSWORD": "synthetic-password",
                       "AUTH_TELEGRAM_HMAC_KEY": base64.b64encode(TEST_HMAC_KEY).decode(), "BOT_USE_PROXY": "false"}
        with patch("app.core.config.load_dotenv"), patch.dict(os.environ, environment, clear=True):
            config = BotConfig.from_env()
            self.assertEqual(config.hmac_key, TEST_HMAC_KEY)
            self.assertNotIn(config.token, repr(config))
            for name, value in (("AUTH_TELEGRAM_HMAC_KEY", "invalid"),
                                ("AUTH_TELEGRAM_HMAC_KEY", base64.b64encode(b"short").decode()),
                                ("BOT_REDIS_USERNAME", "default"), ("BOT_REDIS_PASSWORD", "")):
                with patch.dict(os.environ, {name: value}):
                    with self.assertRaises(ValueError):
                        BotConfig.from_env()

    def test_logging_does_not_expose_external_errors(self):
        record = logging.LogRecord("aiogram.event", logging.ERROR, "", 1, "secret %s", ("123456",), None)
        ExternalErrorFilter().filter(record)
        self.assertNotIn("123456", record.getMessage())
        self.assertNotIn("secret", record.getMessage())
        self.assertIn("&lt;", welcome("<script>"))


class HandlerTests(unittest.IsolatedAsyncioTestCase):
    def message(self, chat_type=ChatType.PRIVATE, user_id=123, text=None):
        return SimpleNamespace(
            chat=SimpleNamespace(type=chat_type, id=user_id),
            from_user=SimpleNamespace(id=user_id, is_bot=False, first_name="<name>"),
            sender_chat=None, text=text or "/start " + payload(), answer=AsyncMock(),
        )

    async def test_private_chat_and_sender_required(self):
        service = SimpleNamespace(issue_code_for_device=AsyncMock())
        for kind in (ChatType.GROUP, ChatType.SUPERGROUP, ChatType.CHANNEL):
            await handle_start(self.message(kind), service)
        for attr, value in (("from_user", None), ("sender_chat", object())):
            message = self.message()
            setattr(message, attr, value)
            await handle_start(message, service)
        message = self.message()
        message.from_user.is_bot = True
        await handle_start(message, service)
        message = self.message()
        message.chat.id = 456
        await handle_start(message, service)
        service.issue_code_for_device.assert_not_awaited()

    async def test_welcome_does_not_issue(self):
        service = SimpleNamespace(issue_code_for_device=AsyncMock())
        message = self.message(text="/start")
        await handle_start(message, service)
        service.issue_code_for_device.assert_not_awaited()
        self.assertIn("&lt;name&gt;", message.answer.call_args.args[0])

    async def test_sender_id_comes_from_telegram(self):
        result = AuthCodeResult("issued", 300, "key", "0042", "issuance-id")
        service = SimpleNamespace(issue_code_for_device=AsyncMock(return_value=result))
        message = self.message()
        await handle_start(message, service)
        service.issue_code_for_device.assert_awaited_once_with(123, message.text.split()[1])
        self.assertIn("<code>0042</code>", message.answer.call_args.args[0])
        self.assertFalse(message.answer.call_args.kwargs["protect_content"])
        keyboard = message.answer.call_args.kwargs["reply_markup"]
        button = keyboard.inline_keyboard[0][0]
        self.assertEqual(button.text, "📋 Скопировать код")
        self.assertEqual(button.copy_text.text, "0042")
        self.assertIsNone(button.callback_data)

    async def test_delivery_failure_cancels_only_own_challenge(self):
        result = AuthCodeResult("issued", 300, "key", "0042", "issuance-id")
        service = SimpleNamespace(issue_code_for_device=AsyncMock(return_value=result), cancel_delivery=AsyncMock())
        message = self.message()
        message.answer.side_effect = [TelegramBadRequest(method=SendMessage(chat_id=123, text="test"),
                                                         message="synthetic delivery error"), None]
        await handle_start(message, service)
        service.cancel_delivery.assert_awaited_once_with(result, 123)
        self.assertIn("60", message.answer.call_args.args[0])

    async def test_other_definitive_rejections_cancel_delivery(self):
        for error_type in (TelegramForbiddenError, TelegramRetryAfter, TelegramEntityTooLarge):
            with self.subTest(error_type=error_type.__name__):
                result = AuthCodeResult("issued", 300, "key", "0042", "issuance-id")
                service = SimpleNamespace(issue_code_for_device=AsyncMock(return_value=result), cancel_delivery=AsyncMock())
                message = self.message()
                kwargs = {"retry_after": 120} if error_type is TelegramRetryAfter else {}
                message.answer.side_effect = [error_type(method=SendMessage(chat_id=123, text="test"),
                                                        message="synthetic rejection", **kwargs), None]
                await handle_start(message, service)
                service.cancel_delivery.assert_awaited_once_with(result, 123)

    async def test_ambiguous_errors_do_not_cancel_delivery(self):
        for error_type in (TelegramNetworkError, TelegramServerError, TelegramAPIError):
            with self.subTest(error_type=error_type.__name__):
                result = AuthCodeResult("issued", 300, "key", "0042", "issuance-id")
                service = SimpleNamespace(issue_code_for_device=AsyncMock(return_value=result), cancel_delivery=AsyncMock())
                message = self.message()
                message.answer.side_effect = [error_type(method=SendMessage(chat_id=123, text="0042"),
                                                        message="synthetic ambiguous failure"), None]
                with self.assertLogs("app.bot.handlers.auth", level="WARNING") as logs:
                    await handle_start(message, service)
                service.cancel_delivery.assert_not_awaited()
                self.assertIn("остаётся действительным", message.answer.call_args.args[0])
                self.assertNotIn("0042", " ".join(logs.output))

    async def test_redis_failure_is_safe(self):
        repository = SimpleNamespace(create=AsyncMock(side_effect=ConnectionError("private internal detail")))
        service = AuthService(repository, TEST_HMAC_KEY)
        message = self.message()
        await handle_start(message, service)
        self.assertNotIn("private internal detail", message.answer.call_args.args[0])
        with self.assertRaises(ServiceError):
            await service.issue_code_for_device(123, payload())

    async def test_connections_close_after_polling(self):
        config = BotConfig("123:synthetic", TEST_HMAC_KEY, "synthetic-password")
        client = SimpleNamespace(ping=AsyncMock(), aclose=AsyncMock())
        session = SimpleNamespace(close=AsyncMock())
        bot = SimpleNamespace(session=session, delete_webhook=AsyncMock())
        with patch("app.bot.runner.build_redis", return_value=client), \
                patch("app.bot.runner.AiohttpSession", return_value=session), \
                patch("app.bot.runner.Bot", return_value=bot), \
                patch("app.bot.runner.Dispatcher") as dispatcher:
            dispatcher.return_value.start_polling = AsyncMock()
            await run_bot(config)
        client.aclose.assert_awaited_once()
        session.close.assert_awaited_once()

    async def test_redis_closes_after_startup_failure(self):
        config = BotConfig("123:synthetic", TEST_HMAC_KEY, "synthetic-password")
        client = SimpleNamespace(ping=AsyncMock(side_effect=ConnectionError()), aclose=AsyncMock())
        with patch("app.bot.runner.build_redis", return_value=client):
            with self.assertRaises(ConnectionError):
                await run_bot(config)
        client.aclose.assert_awaited_once()


class RedisTests(unittest.IsolatedAsyncioTestCase):
    """Always starts a disposable Redis; never connects to an existing server."""

    @classmethod
    def setUpClass(cls):
        binary = os.environ.get("REDIS_SERVER_BIN") or shutil.which("redis-server")
        if not binary:
            raise unittest.SkipTest("Set REDIS_SERVER_BIN to run isolated real Redis/Lua/ACL tests")
        cls.temp = tempfile.TemporaryDirectory(prefix="lifeops-bot-test-")
        cls.addClassCleanup(cls.temp.cleanup)
        cls.socket = str(Path(cls.temp.name) / "redis.sock")
        cls.password = secrets.token_hex(32)
        # Use the exact deployed allowlist, not a more permissive test policy.
        script = (BACK_DIR / "infra/redis/start.sh").read_text()
        policy = script.split("printf 'user lifeops_telegram on #%s ", 1)[1].split("\\n'", 1)[0]
        acl = Path(cls.temp.name) / "users.acl"
        acl.write_text("user default on nopass ~* &* +@all\n" +
                       f"user lifeops_telegram on >{cls.password} {policy}\n")
        cls.process = subprocess.Popen(
            [binary, "--port", "0", "--unixsocket", cls.socket, "--save", "", "--appendonly", "no",
             "--aclfile", str(acl), "--dir", cls.temp.name],
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
        )
        cls.addClassCleanup(cls.stop_redis)
        admin = SyncRedis(unix_socket_path=cls.socket)
        try:
            for _ in range(100):
                try:
                    admin.ping()
                    break
                except ConnectionError:
                    if cls.process.poll() is not None:
                        raise RuntimeError("Isolated Redis startup failed")
                    time.sleep(0.02)
            else:
                raise RuntimeError("Isolated Redis startup timed out")
        finally:
            admin.close()

    @classmethod
    def stop_redis(cls):
        cls.process.terminate()
        try:
            cls.process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            cls.process.kill()
            cls.process.wait(timeout=5)

    async def asyncSetUp(self):
        self.admin = Redis(unix_socket_path=self.socket, db=1, decode_responses=True)
        self.redis = Redis(unix_socket_path=self.socket, db=1, username="lifeops_telegram",
                           password=self.password, decode_responses=True)
        self.repository = AuthRepository(self.redis)
        self.service = AuthService(self.repository, TEST_HMAC_KEY)
        self.account = secrets.randbelow(10**12) + 1
        self.device = uuid4()
        self.thumb = secrets.token_bytes(32)
        self.keys = set()

    async def asyncTearDown(self):
        if self.keys:
            await self.admin.delete(*self.keys)
        await self.redis.aclose()
        await self.admin.aclose()

    async def issue(self, device=None, account=None, thumb=None):
        encoded = payload(device or self.device, thumb or self.thumb)
        target = decode_payload(encoded)
        account = account or self.account
        keys = issuance_keys(target.device_id, target.thumbprint, account)
        self.keys.update(keys)
        return await self.service.issue_code_for_device(account, encoded), keys

    async def test_hash_and_all_ttls(self):
        result, keys = await self.issue()
        self.assertEqual(result.status, "issued")
        self.assertEqual(await self.admin.hgetall(keys[0]), {
            "telegram_id": str(self.account), "code_hash": hash_code(TEST_HMAC_KEY, keys[0], result.code),
            "attempts": "0", "issuance_id": result.issuance_id,
        })
        self.assertRegex(result.issuance_id, r"^[0-9a-f]{32}$")
        self.assertEqual(await self.admin.zrange(keys[3], 0, -1), [result.issuance_id])
        self.assertEqual(await self.admin.zrange(keys[4], 0, -1), [result.issuance_id])
        for key, maximum in zip(keys, (300, 60, 60, 3600, 3600)):
            self.assertTrue(maximum - 2 <= await self.admin.ttl(key) <= maximum)
        await self.admin.pexpire(keys[0], 1)
        await asyncio.sleep(0.02)
        self.assertFalse(await self.admin.exists(keys[0]))

    @unittest.skipUnless(shutil.which("dotnet"), ".NET SDK is required for the Redis verifier contract test")
    async def test_bot_challenge_consumed_by_actual_csharp_verifier(self):
        with patch("app.bot.services.auth.generate_code", return_value="0042"):
            result, keys = await self.issue()
        request = json.dumps({
            "device_id": str(self.device), "thumbprint": base64.b64encode(self.thumb).decode(),
            "secret": base64.b64encode(TEST_HMAC_KEY).decode(), "code": result.code, "socket": self.socket,
        })

        def verify():
            return subprocess.run(
                ["dotnet", "run", "--project", str(SERVICE_DIR / "tests/contract/TelegramContract.csproj"),
                 "--verbosity", "quiet"], input=request, capture_output=True, text=True, timeout=120,
            )

        consumed = await asyncio.to_thread(verify)
        self.assertEqual(consumed.returncode, 0, "C# Redis contract probe failed")
        self.assertEqual(json.loads(consumed.stdout.strip().splitlines()[-1]), {"telegram_id": self.account})
        self.assertFalse(await self.admin.exists(keys[0]))
        reused = await asyncio.to_thread(verify)
        self.assertEqual(reused.returncode, 0, "C# Redis replay probe failed")
        self.assertEqual(json.loads(reused.stdout.strip().splitlines()[-1]), {"error": "AUTH_CODE_EXPIRED"})

    async def test_active_challenge_not_overwritten(self):
        first, keys = await self.issue()
        snapshot = await self.admin.hgetall(keys[0])
        second, _ = await self.issue(account=self.account + 1)
        self.assertEqual(second.status, "active")
        self.assertIsNone(second.code)
        self.assertEqual(await self.admin.hgetall(keys[0]), snapshot)
        self.assertEqual(await self.admin.zcard(keys[3]), 1)
        self.assertNotIn(first.code, repr(first))

    async def test_device_cooldown_survives_key_change(self):
        _, keys = await self.issue()
        result, _ = await self.issue(account=self.account + 1, thumb=secrets.token_bytes(32))
        self.assertEqual(result.status, "cooldown")
        await self.admin.delete(keys[0], keys[1])
        result, _ = await self.issue(account=self.account + 1)
        self.assertEqual(result.status, "issued")

    async def test_account_cooldown_across_devices(self):
        await self.issue()
        result, _ = await self.issue(device=uuid4())
        self.assertEqual(result.status, "cooldown")

    async def test_cooldown_last_fraction_of_second_is_not_bypassed(self):
        _, keys = await self.issue()
        await self.admin.delete(keys[0], keys[2])
        await self.admin.pexpire(keys[1], 400)
        result, _ = await self.issue(account=self.account + 1)
        self.assertEqual(result.status, "cooldown")
        self.assertEqual(result.retry_after, 1)

    async def test_device_sliding_hour_limit(self):
        for index in range(5):
            result, keys = await self.issue(account=self.account + index)
            self.assertEqual(result.status, "issued")
            await self.admin.delete(*keys[:3])
        result, keys = await self.issue(account=self.account + 6)
        self.assertEqual(result.status, "rate")
        self.assertEqual(await self.admin.zcard(keys[3]), 5)
        self.assertFalse(await self.admin.exists(keys[0]))
        # Only test-owned sorted-set timestamps are aged; production policy is unchanged.
        seconds, micros = await self.admin.time()
        for member in await self.admin.zrange(keys[3], 0, -1):
            await self.admin.zadd(keys[3], {member: seconds * 1000 + micros // 1000 - 3600001})
        result, _ = await self.issue(account=self.account + 6)
        self.assertEqual(result.status, "issued")

    async def test_account_hour_limit_across_devices(self):
        for _ in range(5):
            result, keys = await self.issue(device=uuid4())
            self.assertEqual(result.status, "issued")
            await self.admin.delete(*keys[:3])
        result, keys = await self.issue(device=uuid4())
        self.assertEqual(result.status, "rate")
        self.assertEqual(await self.admin.zcard(keys[4]), 5)

    async def test_parallel_requests_issue_once(self):
        results = await asyncio.gather(*(self.issue() for _ in range(20)))
        self.assertEqual(sum(r.status == "issued" for r, _ in results), 1)
        self.assertEqual(await self.admin.zcard(results[0][1][3]), 1)

    async def test_parallel_distinct_devices_same_account(self):
        results = await asyncio.gather(*(self.issue(device=uuid4()) for _ in range(20)))
        self.assertEqual(sum(r.status == "issued" for r, _ in results), 1)
        self.assertEqual(sum(r.status == "cooldown" for r, _ in results), 19)

    async def test_cancel_does_not_refund_limits_or_delete_other_issuance(self):
        result, keys = await self.issue()
        await self.service.cancel_delivery(result, self.account + 1)
        self.assertTrue(await self.admin.exists(keys[0]))
        await self.admin.hset(keys[0], "issuance_id", "NEWER_ISSUANCE")
        await self.service.cancel_delivery(result, self.account)
        self.assertTrue(await self.admin.exists(keys[0]))
        await self.admin.hset(keys[0], "issuance_id", result.issuance_id)
        await self.service.cancel_delivery(result, self.account)
        self.assertFalse(await self.admin.exists(keys[0]))
        self.assertTrue(await self.admin.exists(keys[1], keys[2]))
        self.assertEqual(await self.admin.zcard(keys[3]), 1)
        retry, _ = await self.issue()
        self.assertEqual(retry.status, "cooldown")

    async def test_delayed_cancellation_does_not_delete_new_challenge_with_same_code(self):
        with patch("app.bot.services.auth.generate_code", return_value="0042"):
            old, keys = await self.issue()
            old_hash = await self.admin.hget(keys[0], "code_hash")
            # Simulate expiry/consumption and elapsed cooldowns for this test's keys only.
            await self.admin.delete(*keys[:3])
            new, _ = await self.issue()
        self.assertEqual(old.code, new.code)
        self.assertEqual(await self.admin.hget(keys[0], "code_hash"), old_hash)
        self.assertNotEqual(old.issuance_id, new.issuance_id)
        await self.service.cancel_delivery(old, self.account)
        self.assertEqual(await self.admin.hget(keys[0], "issuance_id"), new.issuance_id)
        self.assertEqual(await self.admin.zcard(keys[3]), 2)
        self.assertEqual(await self.admin.zcard(keys[4]), 2)
        self.assertEqual(await self.admin.exists(keys[1], keys[2]), 2)
        await self.service.cancel_delivery(new, self.account)
        self.assertFalse(await self.admin.exists(keys[0]))
        self.assertEqual(await self.admin.zcard(keys[3]), 2)

    async def test_ambiguous_delivery_preserves_real_challenge_and_limits(self):
        encoded = payload(self.device, self.thumb)
        target = decode_payload(encoded)
        keys = issuance_keys(target.device_id, target.thumbprint, self.account)
        self.keys.update(keys)
        for error_type in (TelegramNetworkError, TelegramServerError):
            # Each subcase has its own test-owned keys and no quota refunds in production.
            if await self.admin.exists(keys[0]):
                await self.admin.delete(*keys)
            message = SimpleNamespace(
                chat=SimpleNamespace(type=ChatType.PRIVATE, id=self.account),
                from_user=SimpleNamespace(id=self.account, is_bot=False, first_name="Test"),
                sender_chat=None, text="/start " + encoded, answer=AsyncMock(),
            )
            message.answer.side_effect = [error_type(method=SendMessage(chat_id=self.account, text="test"),
                                                    message="synthetic uncertain delivery"), None]
            with patch("app.bot.services.auth.generate_code", return_value="0042"):
                await handle_start(message, self.service)
            self.assertEqual(await self.admin.hget(keys[0], "code_hash"), hash_code(TEST_HMAC_KEY, keys[0], "0042"))
            self.assertEqual(await self.admin.hget(keys[0], "attempts"), "0")
            self.assertTrue(0 < await self.admin.ttl(keys[0]) <= 300)
            self.assertEqual(await self.admin.exists(keys[1], keys[2]), 2)
            self.assertEqual(await self.admin.zcard(keys[3]), 1)
            self.assertEqual(await self.admin.zcard(keys[4]), 1)

    async def test_acl_denies_other_namespaces_and_admin_commands(self):
        await self.redis.ping()
        for forbidden in ("auth:sms:challenge:test", "auth:dpop:replay:test", "other-service:test"):
            with self.assertRaises(ResponseError):
                await self.redis.set(forbidden, "test")
            with self.assertRaises(ResponseError):
                await self.redis.eval("return redis.call('SET', KEYS[1], 'test')", 1, forbidden)
            with self.assertRaises(ResponseError):
                await self.redis.eval("return redis.call('SET', ARGV[1], 'test')", 0, forbidden)
        for command in (("CONFIG", "GET", "*"), ("ACL", "LIST"), ("KEYS", "*"), ("FLUSHDB",)):
            with self.assertRaises(ResponseError):
                await self.redis.execute_command(*command)


if __name__ == "__main__":
    unittest.main(verbosity=2)
