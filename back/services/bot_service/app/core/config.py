import base64
import binascii
import os
from dataclasses import dataclass, field
from pathlib import Path

from dotenv import load_dotenv


@dataclass(frozen=True)
class BotConfig:
    token: str = field(repr=False)
    hmac_key: bytes = field(repr=False)
    redis_password: str = field(repr=False)
    redis_host: str = "localhost"
    redis_port: int = 6379
    redis_db: int = 0
    redis_username: str = "lifeops_telegram"
    redis_ssl: bool = False
    use_proxy: bool = False
    proxy_url: str = field(default="", repr=False)
    telegram_request_timeout_seconds: int = 30

    @classmethod
    def from_env(cls) -> "BotConfig":
        # Explicit environment variables take precedence over the service-local file.
        load_dotenv(Path(__file__).resolve().parents[2] / ".env")
        mode = os.environ.get("BOT_USE_PROXY")
        if mode not in ("true", "false"):
            raise ValueError("BOT_USE_PROXY is required and must be exactly true or false.")
        use_proxy = mode == "true"
        proxy_url = os.environ.get("BOT_PROXY_URL", "").strip()
        if use_proxy and proxy_url != "socks5://xray:10808":
            raise ValueError("BOT_PROXY_URL must be socks5://xray:10808 when BOT_USE_PROXY=true.")
        token = os.environ.get("BOT_TOKEN", "").strip()
        password = os.environ.get("BOT_REDIS_PASSWORD", "")
        username = os.environ.get("BOT_REDIS_USERNAME", "lifeops_telegram").strip()
        if not token or not password:
            raise ValueError("BOT_TOKEN and BOT_REDIS_PASSWORD are required.")
        if not username or username == "default":
            raise ValueError("A dedicated Redis ACL user is required.")
        try:
            key = base64.b64decode(os.environ.get("AUTH_TELEGRAM_HMAC_KEY", ""), validate=True)
        except (ValueError, binascii.Error):
            raise ValueError("AUTH_TELEGRAM_HMAC_KEY must be valid Base64.") from None
        if len(key) != 32:
            raise ValueError("AUTH_TELEGRAM_HMAC_KEY must contain exactly 32 bytes.")
        try:
            port = int(os.environ.get("REDIS_PORT", "6379"))
            database = int(os.environ.get("REDIS_DB", "0"))
            timeout = int(os.environ.get("BOT_REQUEST_TIMEOUT_SECONDS", "30"))
        except ValueError:
            raise ValueError("Redis port/database and request timeout must be integers.") from None
        ssl = os.environ.get("REDIS_SSL", "false").lower()
        host = os.environ.get("REDIS_HOST", "localhost").strip()
        if not host or not 1 <= port <= 65535 or database < 0 or not 3 <= timeout <= 60:
            raise ValueError("Invalid Redis endpoint or request timeout.")
        if ssl not in ("true", "false"):
            raise ValueError("REDIS_SSL must be true or false.")
        return cls(
            token=token, hmac_key=key, redis_password=password,
            redis_host=host, redis_port=port, redis_db=database,
            redis_username=username, redis_ssl=ssl == "true",
            use_proxy=use_proxy,
            proxy_url=proxy_url if use_proxy else "",
            telegram_request_timeout_seconds=timeout,
        )
