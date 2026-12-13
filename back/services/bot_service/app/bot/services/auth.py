import base64
import hashlib
import hmac
import re
import secrets
from dataclasses import dataclass, field
from uuid import UUID

from redis.exceptions import RedisError

from app.bot.repositories.auth import AuthRepository, challenge_key


class ValidationError(Exception):
    pass


class ServiceError(Exception):
    pass


@dataclass(frozen=True)
class AuthTarget:
    device_id: str
    thumbprint: str


@dataclass(frozen=True)
class AuthCodeResult:
    status: str
    retry_after: int
    key: str = field(default="", repr=False)
    code: str | None = field(default=None, repr=False)
    issuance_id: str = field(default="", repr=False)


def decode_payload(payload: str) -> AuthTarget:
    if not isinstance(payload, str) or re.fullmatch(r"[A-Za-z0-9_-]{64}", payload) is None:
        raise ValidationError("Invalid authorization payload.")
    raw = base64.b64decode(payload, altchars=b"-_", validate=True)
    if len(raw) != 48:
        raise ValidationError("Invalid authorization payload length.")
    # UUID.bytes uses network order, unlike Guid.ToByteArray()'s mixed endian layout.
    device_id = UUID(bytes=raw[:16])
    if device_id.int == 0:
        raise ValidationError("Device UUID must not be empty.")
    thumbprint = base64.urlsafe_b64encode(raw[16:]).rstrip(b"=").decode("ascii")
    return AuthTarget(str(device_id), thumbprint)


def generate_code() -> str:
    return f"{secrets.randbelow(1_000_000):06d}"


def hash_code(hmac_key: bytes, redis_key: str, code: str) -> str:
    return hmac.new(hmac_key, f"{redis_key}:{code}".encode("utf-8"), hashlib.sha256).hexdigest().upper()


class AuthService:
    def __init__(self, repository: AuthRepository, hmac_key: bytes):
        if len(hmac_key) != 32:
            raise ValueError("Telegram HMAC key must contain exactly 32 bytes.")
        self.repository = repository
        self.hmac_key = hmac_key

    async def issue_code_for_device(self, telegram_id: int, payload: str) -> AuthCodeResult:
        if type(telegram_id) is not int or not 0 < telegram_id <= 9223372036854775807:
            raise ValidationError("Invalid Telegram sender.")
        target = decode_payload(payload)
        key = challenge_key(target.device_id, target.thumbprint)
        code = generate_code()
        digest = hash_code(self.hmac_key, key, code)
        issuance_id = secrets.token_hex(16)
        try:
            result = await self.repository.create(target.device_id, target.thumbprint, telegram_id, digest, issuance_id)
        except RedisError:
            raise ServiceError("Telegram authorization storage is unavailable.") from None
        if result.status != "issued":
            return AuthCodeResult(result.status, result.retry_after)
        return AuthCodeResult(result.status, result.retry_after, key, code, issuance_id)

    async def cancel_delivery(self, result: AuthCodeResult, telegram_id: int) -> None:
        try:
            await self.repository.cancel(result.key, result.issuance_id, telegram_id)
        except RedisError:
            raise ServiceError("Telegram authorization storage is unavailable.") from None
