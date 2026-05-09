from __future__ import annotations

import asyncio
import logging
import re
import secrets
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Optional

from aiogram import Bot as AioBot, Dispatcher, F
from aiogram.client.session.aiohttp import AiohttpSession
from aiogram.exceptions import TelegramConflictError, TelegramNetworkError
from aiogram.filters import Command
from aiogram.types import CallbackQuery, InlineKeyboardButton, InlineKeyboardMarkup, Message
from sqlalchemy import select

from app.core.config import settings
from app.db.db import SessionLocal, ensure_database_exists
from app.db.init_db import init_db
from app.db.models import RegistrationSession, User

logging.basicConfig(
    format="%(asctime)s - %(name)s - %(levelname)s - %(message)s",
    level=logging.INFO,
)
logger = logging.getLogger(__name__)

DEVICE_ID_PATTERN = re.compile(r"^[A-Za-z0-9_.:-]{1,255}$")
REFRESH_CALLBACK_PATTERN = re.compile(r"^refresh:(\d{1,10})$")
STANDARD_USERS_DIR = Path(__file__).resolve().parents[2] / "assets" / "standart_users"


class ValidationError(Exception):
    pass


class NotFoundError(Exception):
    pass


class ServiceError(Exception):
    pass


class DeviceConflictError(Exception):
    pass


def normalize_device_id(raw_device_id: Optional[str]) -> Optional[str]:
    if not isinstance(raw_device_id, str):
        return None

    device_id = raw_device_id.strip()
    if not device_id or len(device_id) != 36:
        return None

    if not DEVICE_ID_PATTERN.fullmatch(device_id):
        return None

    return device_id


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
            telegram_request_timeout_seconds=max(
                3,
                min(settings.bot_request_timeout_seconds, 60),
            ),
        )


@dataclass
class AuthCodeResult:
    registration_session_id: int
    code: str
    expires_at: datetime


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

            # Do not override existing avatar: only fill once if it is empty.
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
    ) -> AuthCodeResult:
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
                registration_session = session.get(
                    RegistrationSession,
                    registration_session_id,
                )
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
                    return AuthCodeResult(
                        registration_session_id=registration_session.id,
                        code=registration_session.code,
                        expires_at=registration_session.expires_at,
                    )
                registration_session.device_id = device_id
                registration_session.session = None
                registration_session.code = code
                registration_session.expires_at = expires_at

            session.commit()
            session.refresh(registration_session)
            return AuthCodeResult(
                registration_session_id=registration_session.id,
                code=registration_session.code,
                expires_at=registration_session.expires_at,
            )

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
            return self.repository.upsert_registration_session(
                user_id=user.user_id,
                device_id=normalized_device_id,
                ttl_minutes=self.code_ttl_minutes,
                force_refresh=False,
            )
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

            return self.repository.upsert_registration_session(
                user_id=existing.user_id,
                device_id=existing.device_id,
                ttl_minutes=self.code_ttl_minutes,
                force_refresh=True,
                registration_session_id=registration_session_id,
            )
        except NotFoundError:
            raise
        except Exception as error:
            logger.exception("Database error while refreshing registration code")
            raise ServiceError("Ошибка при работе с базой данных.") from error


class LifeOpsBot:
    def __init__(self, config: BotConfig, auth_service: AuthService):
        self.config = config
        self.auth_service = auth_service
        self.dispatcher = Dispatcher()
        self.dispatcher.message.register(self.start_handler, Command("start"))
        self.dispatcher.message.register(self.help_handler, Command("help"))
        self.dispatcher.message.register(self.link_handler, Command("link"))
        self.dispatcher.message.register(self.text_fallback_handler, F.text & ~F.text.startswith("/"))
        self.dispatcher.callback_query.register(self.button_handler)

    @staticmethod
    def _build_main_menu_keyboard() -> InlineKeyboardMarkup:
        return InlineKeyboardMarkup(
            inline_keyboard=[
                [InlineKeyboardButton(text="🔐 Как войти через Telegram", callback_data="link_help")],
                [InlineKeyboardButton(text="❓ Помощь", callback_data="help")],
            ]
        )

    @staticmethod
    def _build_code_keyboard(registration_session_id: int) -> InlineKeyboardMarkup:
        return InlineKeyboardMarkup(
            inline_keyboard=[
                [
                    InlineKeyboardButton(
                        text="🔄 Обновить код",
                        callback_data=f"refresh:{registration_session_id}",
                    )
                ],
                [InlineKeyboardButton(text="❓ Помощь", callback_data="help")],
            ]
        )

    def _build_auth_code_text(self, result: AuthCodeResult, refreshed: bool) -> str:
        title = "Код входа обновлён" if refreshed else "Код входа готов"
        expires_at = result.expires_at.astimezone().strftime("%H:%M")
        return (
                f"✅ <b>{title}</b>\n\n"
                "🔐 <b>Авторизация в Life Ops</b>\n\n"
                "Введите код в приложении, чтобы подтвердить вход:\n\n"
                f"<code>{result.code}</code>\n\n"
                f"⏳ Код активен до <b>{expires_at}</b>\n\n"
                "Если вы не запрашивали вход, просто проигнорируйте это сообщение."
            )

    @staticmethod
    def _build_link_help_text() -> str:
        return (
            "🔐 <b>Авторизация через Telegram в Life Ops</b>\n\n"
            "1. Откройте приложение <b>Life Ops</b>\n"
            "2. Перейдите в раздел <b>авторизации через Telegram</b>\n"
            "3. Нажмите кнопку входа через Telegram\n"
            "4. После перехода в бота получите код входа\n\n"
            "Введите код в приложении, чтобы завершить авторизацию."
        )

    @staticmethod
    def _build_help_text() -> str:
        return (
            "🗂 <b>Life Ops Bot</b>\n\n"
            "Этот бот используется для <b>авторизации через Telegram</b> в Life Ops.\n"
            "После успешного входа вы сможете использовать Telegram как канал уведомлений.\n\n"
            "<b>Команды:</b>\n"
            "/start — главное меню\n"
            "/help — помощь\n"
            "/link — инструкция по входу"
        )

    async def _safe_answer_callback_query(
        self,
        query: CallbackQuery,
        text: Optional[str] = None,
        *,
        show_alert: bool = False,
    ) -> bool:
        try:
            if text is None:
                await query.answer()
            else:
                await query.answer(text, show_alert=show_alert)
            return True
        except TelegramNetworkError:
            logger.warning(
                "Timed out while answering callback query id=%s data=%s",
                getattr(query, "id", "unknown"),
                getattr(query, "data", None),
            )
            return False

    @staticmethod
    def _extract_start_arg(message: Message) -> Optional[str]:
        text = (message.text or "").strip()
        parts = text.split(maxsplit=1)
        if len(parts) < 2:
            return None
        arg = parts[1].strip()
        return arg or None

    @staticmethod
    def _extract_phone(message: Message) -> Optional[str]:
        contact = getattr(message, "contact", None)
        if contact is None:
            return None

        user = message.from_user
        if user is None:
            return None

        contact_user_id = getattr(contact, "user_id", None)
        if contact_user_id is not None and contact_user_id != user.id:
            return None

        phone = (getattr(contact, "phone_number", None) or "").strip()
        return phone or None

    @staticmethod
    def _pick_random_standard_user_image() -> Optional[str]:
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
        return f"/assets/standart_users/{selected.name}"

    async def start_handler(self, message: Message) -> None:
        user = message.from_user
        if user is None:
            await message.answer("❌ Не удалось определить Telegram-пользователя.")
            return

        start_arg = self._extract_start_arg(message)
        if not start_arg:
            await message.answer(
                f"👋 Привет, <b>{user.first_name or 'друг'}</b>!\n\n"
                "Я помогу пройти <b>авторизацию через Telegram</b> в Life Ops.\n"
                "Запустите вход из приложения, и я сразу покажу код.",
                parse_mode="HTML",
                reply_markup=self._build_main_menu_keyboard(),
            )
            return

        device_id = normalize_device_id(start_arg)
        if not device_id:
            await message.answer(
                "❌ <b>Неверная ссылка авторизации.</b>\n"
                "Пожалуйста, заново перейдите в бота из приложения Life Ops.",
                parse_mode="HTML",
            )
            return

        try:
            phone = self._extract_phone(message)
            db_user = self.auth_service.repository.get_or_create_user(
                user,
                phone=phone,
                img_path=self._pick_random_standard_user_image(),
            )
            if not db_user.img:
                img_path = self._pick_random_standard_user_image()
                if img_path:
                    self.auth_service.repository.set_user_image_if_empty(
                        user_id=db_user.user_id,
                        img_path=img_path,
                    )

            result = self.auth_service.repository.upsert_registration_session(
                user_id=db_user.user_id,
                device_id=device_id,
                ttl_minutes=self.auth_service.code_ttl_minutes,
                force_refresh=False,
            )
            await message.answer(
                self._build_auth_code_text(result=result, refreshed=False),
                parse_mode="HTML",
                reply_markup=self._build_code_keyboard(result.registration_session_id),
            )
        except ValidationError:
            await message.answer(
                "❌ <b>Неверная ссылка авторизации.</b>\n"
                "Попробуйте снова открыть бота из приложения.",
                parse_mode="HTML",
            )
        except DeviceConflictError:
            await message.answer(
                "❌ <b>Этот код уже связан с другим аккаунтом.</b>\n"
                "Пересоздайте код в приложении и попробуйте снова.",
                parse_mode="HTML",
            )
        except ServiceError:
            await message.answer(
                "❌ <b>Временная ошибка сервера.</b>\nПопробуйте чуть позже.",
                parse_mode="HTML",
            )

    async def help_handler(self, message: Message) -> None:
        await message.answer(
            self._build_help_text(),
            parse_mode="HTML",
            reply_markup=self._build_main_menu_keyboard(),
        )

    async def link_handler(self, message: Message) -> None:
        await message.answer(
            self._build_link_help_text(),
            parse_mode="HTML",
            reply_markup=self._build_main_menu_keyboard(),
        )

    async def text_fallback_handler(self, message: Message) -> None:
        await message.answer(
            "Я помогаю с <b>авторизацией через Telegram</b> в Life Ops.\n\n"
            "<b>Доступные команды:</b>\n"
            "/start — главное меню\n"
            "/help — помощь\n"
            "/link — инструкция по входу",
            parse_mode="HTML",
        )

    async def button_handler(self, query: CallbackQuery) -> None:
        user = query.from_user
        callback_data = (query.data or "").strip()

        if callback_data == "link_help":
            await self._safe_answer_callback_query(query)
            if query.message is not None:
                await query.message.edit_text(
                    self._build_link_help_text(),
                    parse_mode="HTML",
                    reply_markup=InlineKeyboardMarkup(
                        inline_keyboard=[
                            [InlineKeyboardButton(text="❓ Помощь", callback_data="help")]
                        ]
                    ),
                )
            return

        if callback_data == "help":
            await self._safe_answer_callback_query(query)
            if query.message is not None:
                await query.message.edit_text(
                    self._build_help_text(),
                    parse_mode="HTML",
                    reply_markup=self._build_main_menu_keyboard(),
                )
            return

        match = REFRESH_CALLBACK_PATTERN.fullmatch(callback_data)
        if not match:
            await self._safe_answer_callback_query(
                query,
                "❌ Некорректная команда.",
                show_alert=True,
            )
            return

        if user is None:
            await self._safe_answer_callback_query(
                query,
                "❌ Не удалось определить пользователя.",
                show_alert=True,
            )
            return

        registration_session_id = int(match.group(1))

        try:
            result = self.auth_service.refresh_code_by_record(user, registration_session_id)
            await self._safe_answer_callback_query(query, "Код обновлён")
            if query.message is not None:
                await query.message.edit_text(
                    self._build_auth_code_text(result=result, refreshed=True),
                    parse_mode="HTML",
                    reply_markup=self._build_code_keyboard(result.registration_session_id),
                )
        except ValidationError:
            await self._safe_answer_callback_query(
                query,
                "❌ Некорректные данные запроса.",
                show_alert=True,
            )
        except NotFoundError:
            await self._safe_answer_callback_query(
                query,
                "❌ Сессия не найдена или уже недоступна.",
                show_alert=True,
            )
        except ServiceError:
            await self._safe_answer_callback_query(
                query,
                "❌ Ошибка при обновлении кода.",
                show_alert=True,
            )

    async def _run_polling(self) -> None:
        retry_delay_seconds = 5
        max_retry_delay_seconds = 60

        while True:
            session: Optional[AiohttpSession] = None
            if self.config.proxy_url:
                session = AiohttpSession(proxy=self.config.proxy_url)
                logger.info("Telegram bot proxy enabled: %s", self.config.proxy_url)

            bot = AioBot(token=self.config.token, session=session)

            try:
                logger.info("Life Ops bot is starting...")
                await self.dispatcher.start_polling(
                    bot,
                    drop_pending_updates=True,
                    polling_timeout=self.config.telegram_request_timeout_seconds,
                )
                logger.info("Bot polling stopped gracefully.")
                return
            except TelegramConflictError:
                logger.error(
                    "Telegram 409 Conflict: обнаружен второй инстанс бота с этим же токеном."
                )
                return
            except TelegramNetworkError as error:
                logger.warning(
                    "Telegram API network error during startup/polling: %s. Retrying in %s seconds.",
                    error,
                    retry_delay_seconds,
                )
            except Exception:
                logger.exception(
                    "Bot polling crashed unexpectedly. Retrying in %s seconds.",
                    retry_delay_seconds,
                )
            finally:
                await bot.session.close()

            await asyncio.sleep(retry_delay_seconds)
            retry_delay_seconds = min(retry_delay_seconds * 2, max_retry_delay_seconds)

    def run(self) -> None:
        asyncio.run(self._run_polling())


def main() -> None:
    try:
        config = BotConfig.from_env()
    except ValueError as exc:
        print(f"Ошибка конфигурации: {exc}")
        return

    try:
        ensure_database_exists()
        init_db()
    except Exception as exc:
        print(f"Ошибка инициализации БД: {exc}")
        return

    auth_service = AuthService(
        repository=AuthRepository(),
        code_ttl_minutes=config.code_ttl_minutes,
    )
    bot = LifeOpsBot(config=config, auth_service=auth_service)
    bot.run()


if __name__ == "__main__":
    main()
