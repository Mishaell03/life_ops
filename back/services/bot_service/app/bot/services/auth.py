import logging
import re
import secrets
from dataclasses import dataclass
from datetime import datetime
from typing import Optional

from app.bot.repositories.auth import (
    AuthRepository,
    ServiceError,
    ValidationError,
)
from app.db.models import User


logger = logging.getLogger(__name__)

DEVICE_ID_PATTERN = re.compile(r"^[A-Za-z0-9_.:-]{1,255}$")


@dataclass
class AuthCodeResult:
    code: str
    expires_at: datetime


# DEVICE VALIDATION
def normalize_device_id(raw_device_id: Optional[str]) -> Optional[str]:

    if not isinstance(raw_device_id, str):
        return None

    device_id = raw_device_id.strip()

    if len(device_id) > 255:
        return None

    if not DEVICE_ID_PATTERN.fullmatch(device_id):
        return None

    return device_id


# AUTH SERVICE
class AuthService:

    def __init__(
        self,
        repository: AuthRepository,
        code_ttl_minutes: int,
    ):
        self.repository = repository
        self.code_ttl_minutes = code_ttl_minutes

    # FIND USER
    def find_user_by_telegram_id(
        self,
        telegram_id: int,
    ) -> Optional[User]:

        return self.repository.find_user_by_provider(
            provider="tg",
            provider_user_id=str(telegram_id),
        )

    # ISSUE CODE
    def issue_code_for_device(
        self,
        telegram_user,
        device_id: str,
        *,
        phone_hash: Optional[str] = None,
        phone_enc: Optional[bytes] = None,
    ) -> AuthCodeResult:

        normalized_device_id = normalize_device_id(device_id)

        if not normalized_device_id:
            raise ValidationError(
                "Некорректный идентификатор устройства."
            )

        try:

            user = self.repository.get_or_create_telegram_user(
                telegram_user=telegram_user,
                phone_hash=phone_hash,
                phone_enc=phone_enc,
                default_avatar=self._get_default_avatar(),
            )

            challenge = self.repository.create_auth_code(
                user_id=user.user_id,
                device_id=normalized_device_id,
                ttl_minutes=self.code_ttl_minutes,
            )

            return AuthCodeResult(
                code=challenge.code,
                expires_at=challenge.expires_at,
            )

        except ValidationError:
            raise

        except Exception as error:

            logger.exception(
                "Database error while issuing yandex code"
            )

            raise ServiceError(
                "Ошибка при работе с базой данных."
            ) from error

    # DEFAULT AVATAR
    @staticmethod
    def _get_default_avatar() -> str:

        avatars = [
            "default-avatars/user.webp",
            "default-avatars/user2.webp",
            "default-avatars/user3.webp",
            "default-avatars/user4.webp",
            "default-avatars/user5.webp",
            "default-avatars/user6.webp",
            "default-avatars/user7.webp",
            "default-avatars/user8.webp",
            "default-avatars/user9.webp",
            "default-avatars/user10.webp",
            "default-avatars/user11.webp",
        ]

        return secrets.choice(avatars)