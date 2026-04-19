import os

from dotenv import load_dotenv


load_dotenv()


class Settings:
    db_host: str = os.getenv("DB_HOST", "localhost")
    db_port: int = int(os.getenv("DB_PORT", "5432"))
    db_name: str = os.getenv("DB_NAME", "life_ops")
    db_user: str = os.getenv("DB_USER", "postgres")
    db_password: str = os.getenv("DB_PASSWORD", "postgres")
    db_admin_db: str = os.getenv("DB_ADMIN_DB", "postgres")
    api_host: str = os.getenv("API_HOST", "127.0.0.1")
    api_port: int = int(os.getenv("API_PORT", "8000"))
    api_reload: bool = os.getenv("API_RELOAD", "true").strip().lower() in {
        "1",
        "true",
        "yes",
        "on",
    }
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

    @property
    def admin_database_url(self) -> str:
        return (
            f"postgresql+psycopg2://{self.db_user}:{self.db_password}"
            f"@{self.db_host}:{self.db_port}/{self.db_admin_db}"
        )


settings = Settings()
