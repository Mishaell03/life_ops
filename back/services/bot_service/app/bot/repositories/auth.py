import secrets
from datetime import datetime, timedelta, timezone
from typing import Optional

from sqlalchemy import select

from app.db import SessionLocal
from app.db.models import RegistrationSession, User


class ValidationError(Exception):
    pass


class NotFoundError(Exception):
    pass


class ServiceError(Exception):
    pass


class DeviceConflictError(Exception):
    pass


class AuthRepository:
    def find_user_by_telegram_id(self, telegram_id: int) -> Optional[User]:
        with SessionLocal() as session:
            return session.execute(
                select(User).where(User.telegram_id == telegram_id)
            ).scalar_one_or_none()

    def get_or_create_user(
        self,
        telegram_user,
        *,
        phone: Optional[str] = None,
        img_path: Optional[str] = None,
    ) -> User:
        telegram_id = getattr(telegram_user, "id", None)
        if not isinstance(telegram_id, int) or telegram_id <= 0:
            raise ValidationError("Некорректный Telegram-пользователь.")

        first_name = (getattr(telegram_user, "first_name", None) or "").strip()
        last_name = (getattr(telegram_user, "last_name", None) or "").strip()
        username = (getattr(telegram_user, "username", None) or "").strip()

        name = " ".join(part for part in [first_name, last_name] if part)
        if not name:
            name = username or f"User {telegram_id}"

        with SessionLocal() as session:
            user = session.execute(
                select(User).where(User.telegram_id == telegram_id)
            ).scalar_one_or_none()

            if user is None:
                user = User(
                    name=name,
                    phone=phone,
                    telegram_id=telegram_id,
                    img=img_path,
                    is_admin=False,
                    is_blocked=False,
                )
                session.add(user)
                session.commit()
                session.refresh(user)
                return user

            changed = False
            if user.name != name and name:
                user.name = name
                changed = True
            if not user.phone and phone:
                user.phone = phone
                changed = True
            if not user.img and img_path:
                user.img = img_path
                changed = True

            if changed:
                session.commit()
                session.refresh(user)

            return user

    def set_user_image_if_empty(self, *, user_id: int, img_path: str) -> None:
        with SessionLocal() as session:
            user = session.get(User, user_id)
            if user is None or user.img:
                return
            user.img = img_path
            session.commit()

    def get_registration_session_for_user(
        self,
        registration_session_id: int,
        telegram_id: int,
    ) -> Optional[RegistrationSession]:
        with SessionLocal() as session:
            stmt = (
                select(RegistrationSession)
                .join(User, User.user_id == RegistrationSession.user_id)
                .where(
                    RegistrationSession.id == registration_session_id,
                    User.telegram_id == telegram_id,
                )
            )
            return session.execute(stmt).scalar_one_or_none()

    def upsert_registration_session(
        self,
        *,
        user_id: int,
        device_id: str,
        ttl_minutes: int,
        force_refresh: bool,
        registration_session_id: Optional[int] = None,
    ) -> RegistrationSession:
        with SessionLocal() as session:
            conflict_stmt = (
                select(RegistrationSession)
                .where(
                    RegistrationSession.device_id == device_id,
                    RegistrationSession.user_id != user_id,
                )
                .order_by(RegistrationSession.id.desc())
                .limit(1)
            )
            conflicted = session.execute(conflict_stmt).scalar_one_or_none()
            if conflicted is not None:
                raise DeviceConflictError("Идентификатор устройства уже используется другим аккаунтом.")

            code = self._generate_unique_code(session)
            expires_at = datetime.now(timezone.utc) + timedelta(minutes=ttl_minutes)

            if force_refresh and registration_session_id is not None:
                registration_session = session.get(RegistrationSession, registration_session_id)
                if registration_session is None or registration_session.user_id != user_id:
                    raise NotFoundError("Сессия не найдена.")
            else:
                stmt = (
                    select(RegistrationSession)
                    .where(
                        RegistrationSession.user_id == user_id,
                        RegistrationSession.device_id == device_id,
                    )
                    .order_by(RegistrationSession.id.desc())
                    .limit(1)
                )
                registration_session = session.execute(stmt).scalar_one_or_none()

            if registration_session is None:
                registration_session = RegistrationSession(
                    device_id=device_id,
                    user_id=user_id,
                    public_key=None,
                    session=None,
                    code=code,
                    expires_at=expires_at,
                )
                session.add(registration_session)
            else:
                if (
                    not force_refresh
                    and registration_session.expires_at > datetime.now(timezone.utc)
                    and registration_session.session is None
                ):
                    session.expunge(registration_session)
                    return registration_session
                registration_session.device_id = device_id
                registration_session.session = None
                registration_session.code = code
                registration_session.expires_at = expires_at

            session.commit()
            session.refresh(registration_session)
            session.expunge(registration_session)
            return registration_session

    @staticmethod
    def _generate_unique_code(session) -> str:
        for _ in range(20):
            code = f"{secrets.randbelow(10000):04d}"
            stmt = select(RegistrationSession.id).where(
                RegistrationSession.code == code,
                RegistrationSession.expires_at > datetime.now(timezone.utc),
            )
            exists = session.execute(stmt).scalar_one_or_none()
            if exists is None:
                return code
        raise ServiceError("Не удалось сгенерировать код подтверждения.")
