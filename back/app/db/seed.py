from datetime import datetime, timedelta, timezone

from sqlalchemy import delete

from app.db.db import Base, SessionLocal, engine, ensure_database_exists
from app.db.models import RegistrationSession, User


def create_tables() -> None:
    ensure_database_exists()
    Base.metadata.create_all(bind=engine)


def seed_data() -> None:
    create_tables()

    with SessionLocal() as session:
        users_exist = session.query(User.user_id).first()
        if users_exist:
            return

        admin_user = User(
            name="Admin",
            phone="+79990000001",
            # telegram_id=5287879603,
            telegram_id=1287879604,
            img='/assets/standart_users/user.webp',
            is_admin=True,
            is_blocked=False,
        )
        regular_user = User(
            name="User",
            phone="+79990000002",
            telegram_id=100000002,
            img='/assets/standart_users/user2.webp',
            is_admin=False,
            is_blocked=False,
        )

        session.add_all([admin_user, regular_user])
        session.flush()

        registration_sessions = [
            RegistrationSession(
                device_id="device-admin-001",
                user_id=admin_user.user_id,
                public_key="admin-public-key",
                session="admin-session-token",
                code="1111",
                expires_at=datetime.now(timezone.utc) + timedelta(hours=1),
            ),
            RegistrationSession(
                device_id="device-user-001",
                user_id=regular_user.user_id,
                public_key="user-public-key",
                session="user-session-token",
                code="2222",
                expires_at=datetime.now(timezone.utc) + timedelta(hours=1),
            ),
        ]

        session.add_all(registration_sessions)
        session.commit()


def clear_seed_data() -> None:
    create_tables()

    with SessionLocal() as session:
        session.execute(delete(RegistrationSession))
        session.execute(delete(User))
        session.commit()


if __name__ == "__main__":
    seed_data()
