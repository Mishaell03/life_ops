import os
from dataclasses import dataclass
from pathlib import Path

from dotenv import load_dotenv


SERVICE_DIR = Path(__file__).resolve().parents[2]
load_dotenv(SERVICE_DIR / ".env")
load_dotenv()


class Settings:
    db_host: str = os.getenv("USERS_DB_HOST", os.getenv("DB_HOST", "localhost"))
    db_port: int = int(os.getenv("USERS_DB_PORT", os.getenv("DB_PORT", "5432")))
    db_name: str = os.getenv("USERS_DB_NAME", os.getenv("DB_NAME", "life_ops"))
    db_user: str = os.getenv("USERS_DB_USER", os.getenv("DB_USER", "postgres"))
    db_password: str = os.getenv("USERS_DB_PASSWORD", os.getenv("DB_PASSWORD", "postgres"))

    bot_token: str = os.getenv("BOT_TOKEN", "")
    bot_proxy_url: str = os.getenv("BOT_PROXY_URL", "")
    bot_code_ttl_minutes: int = int(os.getenv("BOT_CODE_TTL_MINUTES", "10"))
    bot_request_timeout_seconds: int = int(os.getenv("BOT_REQUEST_TIMEOUT_SECONDS", "10"))

    @property
    def database_url(self) -> str:
        return (
            f"postgresql+psycopg2://{self.db_user}:{self.db_password}"
            f"@{self.db_host}:{self.db_port}/{self.db_name}"
        )


settings = Settings()


@dataclass(frozen=True)
class BotConfig:
    token: str
    proxy_url: str = ""
    code_ttl_minutes: int = 10
    telegram_request_timeout_seconds: int = 10

    @classmethod
    def from_env(cls) -> "BotConfig":
        token = settings.bot_token.strip()
        if not token:
            raise ValueError("BOT_TOKEN не установлен в переменных окружения.")

        return cls(
            token=token,
            proxy_url=settings.bot_proxy_url.strip(),
            code_ttl_minutes=max(1, min(settings.bot_code_ttl_minutes, 30)),
            telegram_request_timeout_seconds=max(3, min(settings.bot_request_timeout_seconds, 60)),
        )
