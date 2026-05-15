import logging
import re
import secrets
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path
from typing import Optional

from app.bot.repositories.auth import (
    AuthRepository,
    DeviceConflictError,
    NotFoundError,
    ServiceError,
    ValidationError,
)
from app.db.models import User


logger = logging.getLogger(__name__)

DEVICE_ID_PATTERN = re.compile(r"^[A-Za-z0-9_.:-]{1,255}$")
STANDARD_USERS_DIR = Path(__file__).resolve().parents[5] / "assets" / "users_avatars"
STANDARD_USERS_PUBLIC_PATH = "/assets/users_avatars"


@dataclass
class AuthCodeResult:
    registration_session_id: int
    code: str
    expires_at: datetime


def normalize_device_id(raw_device_id: Optional[str]) -> Optional[str]:
    if not isinstance(raw_device_id, str):
        return None

    device_id = raw_device_id.strip()
    if len(device_id) != 36:
        return None

    if not DEVICE_ID_PATTERN.fullmatch(device_id):
        return None

    return device_id


def pick_random_standard_user_image() -> Optional[str]:
    if not STANDARD_USERS_DIR.exists():
        return None

    candidates = [
        file_path
        for file_path in STANDARD_USERS_DIR.glob("*.webp")
        if file_path.name.lower() != "blocked.webp"
    ]
    if not candidates:
        return None

    selected = secrets.choice(candidates)
    return f"{STANDARD_USERS_PUBLIC_PATH}/{selected.name}"


class AuthService:
    def __init__(self, repository: AuthRepository, code_ttl_minutes: int):
        self.repository = repository
        self.code_ttl_minutes = code_ttl_minutes

    @staticmethod
    def _require_telegram_user(telegram_user) -> int:
        telegram_id = getattr(telegram_user, "id", None)
        if not isinstance(telegram_id, int) or telegram_id <= 0:
            raise ValidationError("Некорректный Telegram-пользователь.")
        return telegram_id

    def find_user_by_telegram_id(self, telegram_id: int) -> Optional[User]:
        return self.repository.find_user_by_telegram_id(telegram_id)

    def issue_code_for_device(
        self,
        telegram_user,
        device_id: str,
        *,
        phone: Optional[str] = None,
        img_path: Optional[str] = None,
    ) -> AuthCodeResult:
        normalized_device_id = normalize_device_id(device_id)
        if not normalized_device_id:
            raise ValidationError("Некорректный идентификатор устройства.")

        try:
            user = self.repository.get_or_create_user(
                telegram_user,
                phone=phone,
                img_path=img_path,
            )
            registration_session = self.repository.upsert_registration_session(
                user_id=user.user_id,
                device_id=normalized_device_id,
                ttl_minutes=self.code_ttl_minutes,
                force_refresh=False,
            )
            return AuthCodeResult(
                registration_session_id=registration_session.id,
                code=registration_session.code,
                expires_at=registration_session.expires_at,
            )
        except (DeviceConflictError, ValidationError, NotFoundError):
            raise
        except Exception as error:
            logger.exception("Database error while issuing registration code")
            raise ServiceError("Ошибка при работе с базой данных.") from error

    def refresh_code_by_record(self, telegram_user, registration_session_id: int) -> AuthCodeResult:
        telegram_id = self._require_telegram_user(telegram_user)
        if not isinstance(registration_session_id, int) or registration_session_id <= 0:
            raise ValidationError("Некорректный идентификатор сессии.")

        try:
            existing = self.repository.get_registration_session_for_user(
                registration_session_id=registration_session_id,
                telegram_id=telegram_id,
            )
            if existing is None:
                raise NotFoundError("Сессия не найдена.")

            registration_session = self.repository.upsert_registration_session(
                user_id=existing.user_id,
                device_id=existing.device_id,
                ttl_minutes=self.code_ttl_minutes,
                force_refresh=True,
                registration_session_id=registration_session_id,
            )
            return AuthCodeResult(
                registration_session_id=registration_session.id,
                code=registration_session.code,
                expires_at=registration_session.expires_at,
            )
        except NotFoundError:
            raise
        except Exception as error:
            logger.exception("Database error while refreshing registration code")
            raise ServiceError("Ошибка при работе с базой данных.") from error
