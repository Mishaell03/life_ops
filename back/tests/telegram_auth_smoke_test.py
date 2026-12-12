#!/usr/bin/env python3
"""Telegram integration smoke test. Never flushes Redis or deletes database rows.

Run only against a dedicated test AuthService and its isolated Redis/databases.
Install: python -m pip install requests redis cryptography 'psycopg[binary]'
Required environment:
  TELEGRAM_SMOKE_ISOLATED=1
  AUTH_SMOKE_BASE_URL=http://localhost:5000
  AUTH_SMOKE_REDIS_URL=redis://:password@localhost:6379/0
  AUTH_SMOKE_DIRECTORY_DSN=postgresql://user:password@localhost/directory_test
  AUTH_SMOKE_SHARD_DSNS='["postgresql://user:password@localhost/identity_test"]'
  AUTH_TELEGRAM_HMAC_KEY=<same Base64 key as test AuthService>
All identity shards must be listed. Credentials are never printed.
Test accounts remain for inspection; only this run's Redis challenge keys are removed.
For the real bot handler/repository -> AuthService test, also install bot_service's
requirements and set AUTH_SMOKE_BOT_REDIS_URL with the dedicated bot ACL user.
Telegram transport is mocked; all Redis and HTTP/database interactions are real.
"""

import base64
from concurrent.futures import ThreadPoolExecutor
import hashlib
import hmac
import json
import os
import secrets
import threading
import time
import unittest
import uuid

from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.hazmat.primitives.asymmetric.utils import decode_dss_signature, encode_dss_signature
import redis
import requests


def b64url(value):
    return base64.urlsafe_b64encode(value).rstrip(b"=").decode("ascii")


def compact(value):
    return json.dumps(value, separators=(",", ":"), sort_keys=True).encode("ascii")


class Device:
    def __init__(self):
        self.device_id = str(uuid.uuid4())
        self.key = ec.generate_private_key(ec.SECP256R1())
        public = self.key.public_key().public_numbers()
        self.jwk = {
            "kty": "EC", "crv": "P-256",
            "x": b64url(public.x.to_bytes(32, "big")),
            "y": b64url(public.y.to_bytes(32, "big")),
        }
        self.thumbprint = b64url(hashlib.sha256(compact(self.jwk)).digest())

    def proof(self, uri, access_token=None):
        header = {"typ": "dpop+jwt", "alg": "ES256", "jwk": self.jwk}
        payload = {
            "htm": "POST", "htu": uri,
            "iat": int(time.time()), "jti": str(uuid.uuid4()),
        }
        if access_token:
            payload["ath"] = b64url(hashlib.sha256(access_token.encode("ascii")).digest())
        signed = b64url(compact(header)) + "." + b64url(compact(payload))
        r, s = decode_dss_signature(self.key.sign(signed.encode("ascii"), ec.ECDSA(hashes.SHA256())))
        return signed + "." + b64url(r.to_bytes(32, "big") + s.to_bytes(32, "big"))


class DpopSmokeHelperTest(unittest.TestCase):
    """Offline checks for the smoke client's RFC 7638 and ES256 implementation."""

    def test_signed_proof_and_access_token_binding(self):
        device = Device()
        uri = "https://auth.example.test/auth/recovery"
        header, payload, signature = device.proof(uri, "test-access-token").split(".")
        decode = lambda value: base64.urlsafe_b64decode(value + "=" * (-len(value) % 4))
        claims = json.loads(decode(payload))
        self.assertEqual(claims["htu"], uri)
        self.assertEqual(claims["htm"], "POST")
        self.assertEqual(claims["ath"], b64url(hashlib.sha256(b"test-access-token").digest()))
        self.assertEqual(json.loads(decode(header))["jwk"], device.jwk)
        raw = decode(signature)
        self.assertEqual(len(raw), 64)
        der = encode_dss_signature(int.from_bytes(raw[:32], "big"), int.from_bytes(raw[32:], "big"))
        device.key.public_key().verify(der, f"{header}.{payload}".encode(), ec.ECDSA(hashes.SHA256()))
        canonical = ('{"crv":"P-256","kty":"EC","x":"' + device.jwk["x"] +
                     '","y":"' + device.jwk["y"] + '"}').encode()
        self.assertEqual(device.thumbprint, b64url(hashlib.sha256(canonical).digest()))


class TelegramAuthSmokeTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if os.environ.get("TELEGRAM_SMOKE_ISOLATED") != "1":
            raise unittest.SkipTest("Requires explicit TELEGRAM_SMOKE_ISOLATED=1 and dedicated infrastructure")
        import psycopg

        cls.base = os.environ["AUTH_SMOKE_BASE_URL"].rstrip("/")
        cls.hmac_key = base64.b64decode(os.environ["AUTH_TELEGRAM_HMAC_KEY"], validate=True)
        if len(cls.hmac_key) != 32:
            raise ValueError("Telegram HMAC key must contain 32 bytes")
        cls.redis = redis.Redis.from_url(os.environ["AUTH_SMOKE_REDIS_URL"], decode_responses=True)
        cls.redis.ping()
        cls.directory = psycopg.connect(os.environ["AUTH_SMOKE_DIRECTORY_DSN"], autocommit=True)
        cls.addClassCleanup(cls.directory.close)
        cls.shards = []
        for dsn in json.loads(os.environ["AUTH_SMOKE_SHARD_DSNS"]):
            shard = psycopg.connect(dsn, autocommit=True)
            cls.shards.append(shard)
            cls.addClassCleanup(shard.close)
        if not cls.shards:
            raise ValueError("At least one identity shard is required")
        cls.addClassCleanup(cls.redis.close)

    def setUp(self):
        self.device = Device()
        # A new synthetic provider identity for each test, checked before use.
        self.telegram_id = str(10**14 + secrets.randbelow(10**14))
        self.assertEqual(self.directory.execute(
            "SELECT count(*) FROM user_account_provider WHERE provider = 'tg' AND provider_user_id = %s",
            (self.telegram_id,),
        ).fetchone()[0], 0)
        self.challenge_keys = set()
        self.addCleanup(self.cleanup_challenges)

    def cleanup_challenges(self):
        if self.challenge_keys:
            self.redis.delete(*self.challenge_keys)

    def challenge(self, device=None, ttl=300):
        device = device or self.device
        key = f"auth:tg:device:{device.device_id}:{device.thumbprint}"
        code = f"{secrets.randbelow(1000000):06d}"
        digest = hmac.new(self.hmac_key, f"{key}:{code}".encode(), hashlib.sha256).hexdigest().upper()
        # Emulate the bot atomically, without replacing an existing challenge.
        created = self.redis.eval("""
            if redis.call('EXISTS', KEYS[1]) == 1 then return 0 end
            redis.call('HSET', KEYS[1], 'telegram_id', ARGV[1], 'code_hash', ARGV[2], 'attempts', 0)
            redis.call('EXPIRE', KEYS[1], ARGV[3])
            return 1
        """, 1, key, self.telegram_id, digest, ttl)
        self.assertEqual(created, 1, "Refusing to overwrite an existing challenge")
        self.challenge_keys.add(key)
        return code, key

    def post(self, path, body, device=None, token=None, proof=True):
        device = device or self.device
        uri = self.base + path
        headers = {}
        if proof:
            headers["DPoP"] = device.proof(uri, token)
        if token:
            headers["Authorization"] = "DPoP " + token
        return requests.post(uri, json=body, headers=headers, timeout=20, allow_redirects=False)

    def login(self, code, device=None, proof=True):
        device = device or self.device
        return self.post("/auth/telegram", {
            "device_id": device.device_id, "code": code, "language": "ru",
        }, device=device, proof=proof)

    def success(self, response):
        self.assertEqual(response.status_code, 200, "Expected successful authentication")
        data = response.json()
        self.assertNotIn("is_verified", data)
        self.assertEqual(data["token_type"], "DPoP")
        payload = data["access_token"].split(".")[1]
        claims = json.loads(base64.urlsafe_b64decode(payload + "=" * (-len(payload) % 4)))
        self.assertNotIn("is_verified", claims)
        self.assertEqual(claims["cnf"]["jkt"], self.device.thumbprint)
        return data

    def error(self, response, code):
        self.assertTrue(400 <= response.status_code < 500, "Expected client error")
        self.assertEqual(response.json().get("error", {}).get("code"), code)

    def session(self, data):
        matches = []
        for shard in self.shards:
            row = shard.execute(
                "SELECT is_verified, provider, revoked_at FROM user_sessions WHERE user_id = %s AND id = %s",
                (data["user_id"], data["session_id"]),
            ).fetchone()
            if row:
                matches.append((shard, row))
        self.assertEqual(len(matches), 1)
        return matches[0]

    def test_registration_recovery_sessions_refresh_logout(self):
        code, _ = self.challenge()
        first = self.success(self.login(code))
        self.assertIsNone(first["recovery_key"])
        self.assertEqual(self.session(first)[1][:2], (True, "tg"))

        # Previous sessions alone must not make an account existing.
        code, _ = self.challenge()
        second = self.success(self.login(code))
        self.assertEqual(first["user_id"], second["user_id"])
        self.assertEqual(self.session(second)[1][:2], (True, "tg"))
        recovery = {name: base64.b64encode(secrets.token_bytes(size)).decode() for name, size in (
            ("salt", 16), ("encrypted_master_key", 32), ("nonce", 12), ("tag", 16),
        )}
        created = self.post("/auth/recovery", recovery, token=first["access_token"])
        self.assertEqual(created.status_code, 200)
        self.error(self.post("/auth/recovery", recovery, token=first["access_token"]), "RECOVERY_KEY_ALREADY_EXISTS")

        code, _ = self.challenge()
        existing = self.success(self.login(code))
        self.assertEqual(first["user_id"], existing["user_id"])
        self.assertEqual(existing["recovery_key"], recovery)
        shard, row = self.session(existing)
        self.assertEqual(row[:2], (False, "tg"))
        refreshed = self.success(self.post("/auth/refresh", {"refresh_token": existing["refresh_token"]}))
        self.assertEqual(refreshed["session_id"], existing["session_id"])
        self.assertFalse(self.session(existing)[1][0])
        self.error(self.post("/auth/refresh", {"refresh_token": existing["refresh_token"]}, device=Device()),
                   "AUTH_INVALID_REFRESH_TOKEN")

        # Age only this test's own session to exercise automatic verification.
        delay = int(os.environ.get("AUTH_SESSION_VERIFY_AFTER_SECONDS", "259200"))
        shard.execute(
            "UPDATE user_sessions SET created_at = clock_timestamp() - (%s * interval '1 second') "
            "WHERE user_id = %s AND id = %s",
            (delay + 60, existing["user_id"], existing["session_id"]),
        )
        refreshed = self.success(self.post("/auth/refresh", {"refresh_token": existing["refresh_token"]}))
        self.assertTrue(self.session(existing)[1][0])

        directory = self.directory.execute(
            "SELECT d.user_id, d.public_id, d.status, d.phone_enc, d.phone_hash "
            "FROM user_account_provider p JOIN user_directory d USING (user_id) "
            "WHERE p.provider = 'tg' AND p.provider_user_id = %s", (self.telegram_id,),
        ).fetchall()
        self.assertEqual(len(directory), 1)
        self.assertEqual(str(directory[0][0]), first["user_id"])
        self.assertEqual(directory[0][2:], ("active", None, None))
        users = []
        for connection in self.shards:
            users.extend(connection.execute("SELECT public_id, phone_enc FROM users WHERE user_id = %s",
                                            (first["user_id"],)).fetchall())
        self.assertEqual(users, [(directory[0][1], None)])

        for session in (first, second, refreshed):
            response = self.post("/auth/logout", {}, token=session["access_token"])
            self.assertEqual(response.status_code, 204)
            self.assertIsNotNone(self.session(session)[1][2])
            self.error(self.post("/auth/refresh", {"refresh_token": session["refresh_token"]}),
                       "AUTH_INVALID_REFRESH_TOKEN")

    def test_invalid_code_and_attempt_limit(self):
        code, key = self.challenge()
        wrong = "000000" if code != "000000" else "000001"
        for attempt in range(1, 6):
            self.error(self.login(wrong), "AUTH_INVALID_CODE" if attempt < 5 else "AUTH_ATTEMPTS_EXCEEDED")
            if attempt < 5:
                self.assertEqual(self.redis.hget(key, "attempts"), str(attempt))
        self.assertFalse(self.redis.exists(key))
        self.error(self.login(code), "AUTH_CODE_EXPIRED")

    def test_expired_code(self):
        code, key = self.challenge(ttl=1)
        deadline = time.monotonic() + 5
        while self.redis.exists(key) and time.monotonic() < deadline:
            time.sleep(0.05)
        self.assertFalse(self.redis.exists(key))
        self.error(self.login(code), "AUTH_CODE_EXPIRED")

    def test_request_validation_does_not_consume_challenge(self):
        code, key = self.challenge()
        valid = {"device_id": self.device.device_id, "code": code, "language": "ru"}
        for field, value in (("device_id", str(uuid.UUID(int=0))), ("device_id", "not-a-uuid"),
                             ("code", "12345"), ("code", "abcdef"), ("code", "１２３４５６"),
                             ("language", "de")):
            response = self.post("/auth/telegram", {**valid, field: value})
            self.assertEqual(response.status_code, 400)
            self.assertEqual(self.redis.hget(key, "attempts"), "0")
        self.success(self.login(code))

    def test_correct_code_after_failed_attempt(self):
        code, key = self.challenge()
        wrong = "000000" if code != "000000" else "000001"
        self.error(self.login(wrong), "AUTH_INVALID_CODE")
        self.assertEqual(self.redis.hget(key, "attempts"), "1")
        self.assertTrue(0 < self.redis.ttl(key) <= 300)
        self.success(self.login(code))
        self.assertFalse(self.redis.exists(key))

    def test_device_key_binding_and_proof_before_code(self):
        code, key = self.challenge()
        self.error(self.login(code, proof=False), "AUTH_INVALID_DPOP_PROOF")
        other = Device()
        self.error(self.login(code, other), "AUTH_CODE_EXPIRED")
        other.device_id = self.device.device_id
        self.error(self.login(code, other), "AUTH_CODE_EXPIRED")
        other.key = self.device.key
        other.jwk = self.device.jwk
        other.device_id = str(uuid.uuid4())
        self.error(self.login(code, other), "AUTH_CODE_EXPIRED")
        self.assertEqual(self.redis.hget(key, "attempts"), "0")
        self.success(self.login(code))
        self.error(self.login(code), "AUTH_CODE_EXPIRED")

    def test_parallel_code_consumption(self):
        code, key = self.challenge()
        barrier = threading.Barrier(2)

        def consume(_):
            barrier.wait(timeout=10)
            return self.login(code)

        with ThreadPoolExecutor(max_workers=2) as pool:
            responses = list(pool.map(consume, range(2)))
        self.assertEqual(sum(r.status_code == 200 for r in responses), 1)
        for response in responses:
            if response.status_code == 200:
                self.success(response)
            else:
                self.error(response, "AUTH_CODE_EXPIRED")
        self.assertFalse(self.redis.exists(key))
        self.assertEqual(self.directory.execute(
            "SELECT count(*) FROM user_account_provider WHERE provider = 'tg' AND provider_user_id = %s",
            (self.telegram_id,),
        ).fetchone()[0], 1)

    def test_parallel_registration_same_provider(self):
        devices = [self.device, Device()]
        challenges = [self.challenge(device)[0] for device in devices]
        barrier = threading.Barrier(2)

        def register(index):
            barrier.wait(timeout=10)
            response = self.login(challenges[index], devices[index])
            self.assertEqual(response.status_code, 200)
            return response.json()

        with ThreadPoolExecutor(max_workers=2) as pool:
            results = list(pool.map(register, range(2)))
        self.assertEqual(results[0]["user_id"], results[1]["user_id"])
        self.assertNotEqual(results[0]["session_id"], results[1]["session_id"])
        for result in results:
            self.assertEqual(self.session(result)[1][:2], (True, "tg"))
        self.assertEqual(self.directory.execute(
            "SELECT count(*) FROM user_account_provider WHERE provider = 'tg' AND provider_user_id = %s",
            (self.telegram_id,),
        ).fetchone()[0], 1)

    def test_bot_handler_to_authservice_recovery_refresh_logout(self):
        bot_url = os.environ.get("AUTH_SMOKE_BOT_REDIS_URL")
        if not bot_url:
            self.skipTest("AUTH_SMOKE_BOT_REDIS_URL is required for the bot integration test")
        import asyncio
        from pathlib import Path
        import re
        import sys
        from types import SimpleNamespace
        from unittest.mock import AsyncMock

        sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "services/bot_service"))
        from app.bot.handlers.auth import handle_start
        from app.bot.repositories.auth import AuthRepository, issuance_keys
        from app.bot.services.auth import AuthService
        from redis.asyncio import Redis

        encoded = b64url(uuid.UUID(self.device.device_id).bytes +
                         base64.urlsafe_b64decode(self.device.thumbprint + "="))
        keys = issuance_keys(self.device.device_id, self.device.thumbprint, int(self.telegram_id))
        self.challenge_keys.update(keys)

        async def bot_issue():
            client = Redis.from_url(bot_url, decode_responses=True)
            try:
                service = AuthService(AuthRepository(client), self.hmac_key)
                message = SimpleNamespace(
                    chat=SimpleNamespace(type="private", id=int(self.telegram_id)),
                    from_user=SimpleNamespace(id=int(self.telegram_id), is_bot=False, first_name="Smoke"),
                    sender_chat=None, text="/start " + encoded, answer=AsyncMock(),
                )
                await handle_start(message, service)
                message.answer.assert_awaited_once()
                match = re.search(r"<tg-spoiler>([0-9]{6})</tg-spoiler>", message.answer.call_args.args[0])
                self.assertIsNotNone(match, "Bot did not deliver an authorization code")
                return match.group(1)
            finally:
                await client.aclose()

        first = self.success(self.login(asyncio.run(bot_issue())))
        self.assertEqual(self.session(first)[1][:2], (True, "tg"))
        self.assertIsNone(first["recovery_key"])
        recovery = {name: base64.b64encode(secrets.token_bytes(size)).decode() for name, size in (
            ("salt", 16), ("encrypted_master_key", 32), ("nonce", 12), ("tag", 16),
        )}
        self.assertEqual(self.post("/auth/recovery", recovery, token=first["access_token"]).status_code, 200)
        # Expire only this test account/device's cooldowns to avoid a 60-second wait.
        for key in keys[1:3]:
            self.redis.pexpire(key, 1)
        time.sleep(0.05)
        existing = self.success(self.login(asyncio.run(bot_issue())))
        self.assertEqual(existing["user_id"], first["user_id"])
        self.assertEqual(existing["recovery_key"], recovery)
        self.assertEqual(self.session(existing)[1][:2], (False, "tg"))
        self.success(self.post("/auth/refresh", {"refresh_token": existing["refresh_token"]}))
        self.assertFalse(self.session(existing)[1][0])
        self.assertEqual(self.directory.execute(
            "SELECT count(*) FROM user_account_provider WHERE provider = 'tg' AND provider_user_id = %s",
            (self.telegram_id,),
        ).fetchone()[0], 1)
        users = []
        for connection in self.shards:
            users.extend(connection.execute("SELECT phone_enc FROM users WHERE user_id = %s",
                                            (first["user_id"],)).fetchall())
        self.assertEqual(users, [(None,)])
        for session in (first, existing):
            self.assertEqual(self.post("/auth/logout", {}, token=session["access_token"]).status_code, 204)
            self.error(self.post("/auth/refresh", {"refresh_token": session["refresh_token"]}),
                       "AUTH_INVALID_REFRESH_TOKEN")


if __name__ == "__main__":
    unittest.main(verbosity=2)
