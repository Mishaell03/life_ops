from app.db.db import Base, engine, ensure_database_exists
from app.db import models  # noqa: F401


def init_db() -> None:
    ensure_database_exists()
    Base.metadata.create_all(bind=engine)


def reset_db() -> None:
    ensure_database_exists()
    Base.metadata.drop_all(bind=engine)
    Base.metadata.create_all(bind=engine)


if __name__ == "__main__":
    init_db()
