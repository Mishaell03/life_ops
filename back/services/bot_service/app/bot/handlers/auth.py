import logging
import re
from typing import Optional

from aiogram import F, Router
from aiogram.filters import Command
from aiogram.types import Message

from app.bot.keyboards.auth import build_main_menu_keyboard, build_help_keyboard
from app.bot.repositories.auth import (
    ServiceError,
    ValidationError,
)
from app.bot.services.auth import AuthCodeResult, AuthService


logger = logging.getLogger(__name__)

DEVICE_ID_PATTERN = re.compile(r"^[A-Za-z0-9_.:-]{1,255}$")


def build_auth_router(auth_service: AuthService) -> Router:
    router = Router(name="yandex")

    
    # START
    @router.message(Command("start"))
    async def start_handler(message: Message) -> None:

        user = message.from_user

        if user is None:
            await message.answer(
                "❌ Не удалось определить Telegram пользователя."
            )
            return

        start_arg = _extract_start_arg(message)

        # обычный старт
        if not start_arg:
            await message.answer(
                f"👋 Привет, <b>{user.first_name or 'друг'}</b>!\n\n"
                "Этот бот используется для авторизации в <b>Life Ops</b>.",
                parse_mode="HTML",
                reply_markup=build_main_menu_keyboard(),
            )
            return

        device_id = normalize_device_id(start_arg)

        if not device_id:
            await message.answer(
                "❌ Некорректная ссылка авторизации.",
                parse_mode="HTML",
            )
            return

        try:

            result = auth_service.issue_code_for_device(
                telegram_user=user,
                device_id=device_id,
            )

            await message.answer(
                _build_auth_code_text(result),
                parse_mode="HTML",
            )

        except ValidationError:

            await message.answer(
                "❌ Ошибка авторизации.",
                parse_mode="HTML",
            )

        except ServiceError:

            await message.answer(
                "❌ Временная ошибка сервера.",
                parse_mode="HTML",
            )

    @router.callback_query()
    async def callback_handler(query):

        data = (query.data or "").strip()

        if data == "help":

            await query.answer()

            if query.message:
                await query.message.edit_text(
                    _build_help_text(),
                    parse_mode="HTML",
                    reply_markup=build_help_keyboard(),
                )

            return

        if data == "link_help":

            await query.answer()

            if query.message:
                await query.message.edit_text(
                    _build_link_help_text(),
                    parse_mode="HTML",
                    reply_markup=build_help_keyboard(),
                )

            return

        if data == "main_menu":

            await query.answer()

            user = query.from_user

            if query.message:
                await query.message.edit_text(
                    f"👋 Привет, <b>{user.first_name or 'друг'}</b>!\n\n"
                    "Этот бот используется для авторизации в <b>Life Ops</b>.",
                    parse_mode="HTML",
                    reply_markup=build_main_menu_keyboard(),
                )

            return
    
    # HELP
    @router.message(Command("help"))
    async def help_handler(message: Message) -> None:

        await message.answer(
            _build_help_text(),
            parse_mode="HTML",
            reply_markup=build_main_menu_keyboard(),
        )
    
    # FALLBACK
    @router.message(F.text & ~F.text.startswith("/"))
    async def text_fallback_handler(message: Message) -> None:

        await message.answer(
            "Используйте приложение <b>Life Ops</b> для входа через Telegram.",
            parse_mode="HTML",
        )

    return router

# HELPERS
def normalize_device_id(raw_device_id: Optional[str]) -> Optional[str]:

    if not isinstance(raw_device_id, str):
        return None

    device_id = raw_device_id.strip()

    if len(device_id) > 255:
        return None

    if not DEVICE_ID_PATTERN.fullmatch(device_id):
        return None

    return device_id


def _extract_start_arg(message: Message) -> Optional[str]:

    text = (message.text or "").strip()

    parts = text.split(maxsplit=1)

    if len(parts) < 2:
        return None

    arg = parts[1].strip()

    return arg or None


def _build_auth_code_text(result: AuthCodeResult) -> str:

    return (
        f"<b>Код для входа в LifeOps:</b> <tg-spoiler>{result.code}</tg-spoiler>. Не давайте код никому, даже если его требуют от имени LifeOps!\n\n"
        f"❗️Этот код используется для входа в Ваш аккаунт в LifeOps.Он не может быть использован для чего-либо ещё.\n\n"
        f"Если Вы не запрашивали код для входа, проигнорируйте это сообщение."
    )


def _build_help_text() -> str:

    return (
        "🗂 <b>Life Ops Bot</b>\n\n"
        "Бот используется для входа в приложение через Telegram.\n\n"
        "Для получения кода авторизации откройте приложение Life Ops."
    )

def _build_link_help_text() -> str:

    return (
        "🔐 <b>Как войти через Telegram</b>\n\n"
        "1. Откройте приложение Life Ops\n"
        "2. Выберите вход через Telegram\n"
        "3. Перейдите в бота\n"
        "4. Получите код авторизации\n"
        "5. Введите код в приложении"
    )