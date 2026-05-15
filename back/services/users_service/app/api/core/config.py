import os
from pathlib import Path

from dotenv import load_dotenv


SERVICE_DIR = Path(__file__).resolve().parents[3]
load_dotenv(SERVICE_DIR / ".env")
load_dotenv()


class Settings:
    db_host: str = os.getenv("USERS_DB_HOST", os.getenv("DB_HOST", "localhost"))
    db_port: int = int(os.getenv("USERS_DB_PORT", os.getenv("DB_PORT", "5432")))
    db_name: str = os.getenv("USERS_DB_NAME", os.getenv("DB_NAME", "life_ops"))
    db_user: str = os.getenv("USERS_DB_USER", os.getenv("DB_USER", "postgres"))
    db_password: str = os.getenv("USERS_DB_PASSWORD", os.getenv("DB_PASSWORD", "postgres"))

    api_host: str = os.getenv("USERS_API_HOST", os.getenv("API_HOST", "127.0.0.1"))
    api_port: int = int(os.getenv("USERS_API_PORT", os.getenv("API_PORT", "8000")))
    api_reload: bool = os.getenv("USERS_API_RELOAD", os.getenv("API_RELOAD", "true")).strip().lower() in {
        "1",
        "true",
        "yes",
        "on",
    }

    @property
    def database_url(self) -> str:
        return (
            f"postgresql+psycopg2://{self.db_user}:{self.db_password}"
            f"@{self.db_host}:{self.db_port}/{self.db_name}"
        )


settings = Settings()
