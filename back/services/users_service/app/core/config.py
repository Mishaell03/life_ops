import os
from ipaddress import ip_network
from pathlib import Path

from dotenv import load_dotenv

BASE_DIR = Path(__file__).resolve().parents[3]
load_dotenv(BASE_DIR / ".env")
load_dotenv()


class Settings:
    # DATABASE
    db_host: str = os.getenv("DB_HOST")
    db_port: int = int(os.getenv("DB_PORT", "5432"))
    db_name: str = os.getenv("DB_NAME")
    db_user: str = os.getenv("DB_USER")
    db_password: str = os.getenv("DB_PASSWORD")

    redis_password: str = os.getenv("REDIS_PASSWORD")
    redis_db: str = os.getenv("REDIS_DB")
    redis_host: str = os.getenv("REDIS_HOST")
    redis_port: str = os.getenv("REDIS_PORT")

    db_admin_db: str = os.getenv("DB_ADMIN_DB")

    # API
    api_host: str = os.getenv("API_HOST")

    api_port: int = int(os.getenv("API_PORT", "8000"))

    api_reload: bool = (
            os.getenv("API_RELOAD", "false")
            .strip()
            .lower()
            in {
                "1",
                "true",
                "yes",
                "on",
            }
    )

    trusted_proxies: list = [
        ip_network(network.strip())
        for network in os.getenv(
            "TRUSTED_PROXIES"
        ).split(",")
    ]

    # GEOIP 2
    geoip_db_path: str = os.getenv("GEOIP_DB_PATH")

    # MINIO
    minio_endpoint: str = os.getenv("MINIO_ENDPOINT")
    minio_access_key: str = os.getenv("MINIO_ACCESS_KEY")
    minio_secret_key: str = os.getenv("MINIO_SECRET_KEY")

    minio_bucket_avatars: str = os.getenv("MINIO_BUCKET_AVATARS")
    minio_bucket_default_avatars: str = os.getenv("MINIO_BUCKET_DEFAULT_AVATARS")

    minio_secure: bool = (
            os.getenv("MINIO_SECURE", "false")
            .strip()
            .lower()
            in {
                "1",
                "true",
                "yes",
                "on",
            }
    )

    yandex_client_id: str = os.getenv("YANDEX_CLIENT_ID")
    yandex_client_secret: str = os.getenv("YANDEX_CLIENT_SECRET")
    yandex_redirect_url_web: str = os.getenv("YANDEX_REDIRECT_URL_WEB")
    yandex_redirect_url_mobile: str = os.getenv("YANDEX_REDIRECT_URL_MOBILE")
    yandex_token_url: str = os.getenv("YANDEX_TOKEN_URL")
    yandex_info_url: str = os.getenv("YANDEX_INFO_URL")

    hash_secret: str = os.getenv("HASH_SECRET")
    encryption_key: str = os.getenv("ENCRYPTION_KEY")

    # redis
    @property
    def redis_url(self):
        return (
            f"redis://:{self.redis_password}"
            f"@{self.redis_host}:{self.redis_port}"
            f"/{self.redis_db}"
        )

    # DATABASE URL
    @property
    def database_url(self) -> str:
        return (
            f"postgresql+psycopg2://"
            f"{self.db_user}:{self.db_password}"
            f"@{self.db_host}:{self.db_port}"
            f"/{self.db_name}"
        )

    # DATABASE DSN для asyncpg (WS listen/notify)
    @property
    def database_dsn(self) -> str:
        return (
            f"postgresql://"
            f"{self.db_user}:{self.db_password}"
            f"@{self.db_host}:{self.db_port}"
            f"/{self.db_name}"
        )


settings = Settings()
