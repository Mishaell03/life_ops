import secrets
from datetime import datetime, timedelta, timezone
from typing import Optional

from sqlalchemy import select

from app.db import SessionLocal
from app.db.models import AuthChallenges, User, UserAccountProvider


# ERRORS
class ValidationError(Exception):
    pass


class ServiceError(Exception):
    pass


# REPOSITORY
class AuthRepository:

    # USER
    def find_user_by_provider(
        self,
        provider: str,
        provider_user_id: str,
    ) -> Optional[User]:

        with SessionLocal() as session:
            stmt = (
                select(User)
                .join(
                    UserAccountProvider,
                    User.user_id == UserAccountProvider.user_id,
                )
                .where(
                    UserAccountProvider.provider == provider,
                    UserAccountProvider.provider_user_id == provider_user_id,
                )
            )

            return session.execute(stmt).scalar_one_or_none()

    def get_or_create_telegram_user(
        self,
        telegram_user,
        *,
        phone_hash: Optional[str] = None,
        phone_enc: Optional[bytes] = None,
        default_avatar: Optional[str] = None,
    ) -> User:

        telegram_id = getattr(telegram_user, "id", None)

        if not isinstance(telegram_id, int) or telegram_id <= 0:
            raise ValidationError("Некорректный Telegram пользователь.")

        first_name = (getattr(telegram_user, "first_name", None) or "").strip()
        last_name = (getattr(telegram_user, "last_name", None) or "").strip()
        username = (getattr(telegram_user, "username", None) or "").strip()

        name = " ".join(part for part in [first_name, last_name] if part)

        if not name:
            name = username or f"user_{telegram_id}"

        with SessionLocal() as session:

            # SEARCH EXISTING USER
            stmt = (
                select(User)
                .join(
                    UserAccountProvider,
                    User.user_id == UserAccountProvider.user_id,
                )
                .where(
                    UserAccountProvider.provider == "tg",
                    UserAccountProvider.provider_user_id == str(telegram_id),
                )
            )

            user = session.execute(stmt).scalar_one_or_none()

            # CREATE NEW USER
            if user is None:

                user = User(
                    name=name,
                    phone_hash=phone_hash,
                    phone_enc=phone_enc,
                    img=default_avatar,
                    is_admin=False,
                    is_blocked=False,
                )

                session.add(user)
                session.flush()

                provider = UserAccountProvider(
                    user_id=user.user_id,
                    provider="tg",
                    provider_user_id=str(telegram_id),
                )

                session.add(provider)

                session.commit()
                session.refresh(user)

                return user

            # UPDATE EXISTING USER
            changed = False

            if name and user.name != name:
                user.name = name
                changed = True

            if not user.phone_hash and phone_hash:
                user.phone_hash = phone_hash
                user.phone_enc = phone_enc
                changed = True

            if not user.img and default_avatar:
                user.img = default_avatar
                changed = True

            if changed:
                session.commit()
                session.refresh(user)

            return user

    # AUTH CODE
    def create_auth_code(
        self,
        *,
        user_id: int,
        device_id: str,
        ttl_minutes: int = 15,
    ) -> AuthChallenges:

        with SessionLocal() as session:

            now = datetime.now(timezone.utc)

            # DELETE OLD DEVICE CODES
            session.query(AuthChallenges).filter(
                AuthChallenges.device_id == device_id
            ).delete()

            code = self._generate_unique_code(session)

            challenge = AuthChallenges(
                user_id=user_id,
                device_id=device_id,
                code=code,
                expires_at=now + timedelta(minutes=ttl_minutes),
            )

            session.add(challenge)

            session.commit()
            session.refresh(challenge)

            return challenge

    # CODE GENERATION
    @staticmethod
    def _generate_unique_code(session) -> str:

        now = datetime.now(timezone.utc)

        for _ in range(20):

            code = f"{secrets.randbelow(10000):04d}"

            stmt = select(AuthChallenges.id).where(
                AuthChallenges.code == code,
                AuthChallenges.expires_at > now,
            )

            exists = session.execute(stmt).scalar_one_or_none()

            if exists is None:
                return code

        raise ServiceError("Не удалось создать код авторизации.")