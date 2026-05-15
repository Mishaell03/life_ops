import logging
import re
from typing import Optional

from aiogram import F, Router
from aiogram.exceptions import TelegramNetworkError
from aiogram.filters import Command
from aiogram.types import CallbackQuery, Message

from app.bot.keyboards.auth import build_code_keyboard, build_help_only_keyboard, build_main_menu_keyboard
from app.bot.repositories.auth import DeviceConflictError, NotFoundError, ServiceError, ValidationError
from app.bot.services.auth import AuthCodeResult, AuthService, normalize_device_id, pick_random_standard_user_image


logger = logging.getLogger(__name__)

REFRESH_CALLBACK_PATTERN = re.compile(r"^refresh:(\d{1,10})$")


def build_auth_router(auth_service: AuthService) -> Router:
    router = Router(name="auth")

    @router.message(Command("start"))
    async def start_handler(message: Message) -> None:
        user = message.from_user
        if user is None:
            await message.answer("❌ Не удалось определить Telegram-пользователя.")
            return

        start_arg = _extract_start_arg(message)
        if not start_arg:
            await message.answer(
                f"👋 Привет, <b>{user.first_name or 'друг'}</b>!\n\n"
                "Я помогу пройти <b>авторизацию через Telegram</b> в Life Ops.\n"
                "Запустите вход из приложения, и я сразу покажу код.",
                parse_mode="HTML",
                reply_markup=build_main_menu_keyboard(),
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
            phone = _extract_phone(message)
            result = auth_service.issue_code_for_device(
                user,
                device_id,
                phone=phone,
                img_path=pick_random_standard_user_image(),
            )
            await message.answer(
                _build_auth_code_text(result=result),
                parse_mode="HTML",
                reply_markup=build_code_keyboard(result.registration_session_id),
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

    @router.message(Command("help"))
    async def help_handler(message: Message) -> None:
        await message.answer(
            _build_help_text(),
            parse_mode="HTML",
            reply_markup=build_main_menu_keyboard(),
        )

    @router.message(Command("link"))
    async def link_handler(message: Message) -> None:
        await message.answer(
            _build_link_help_text(),
            parse_mode="HTML",
            reply_markup=build_main_menu_keyboard(),
        )

    @router.message(F.text & ~F.text.startswith("/"))
    async def text_fallback_handler(message: Message) -> None:
        await message.answer(
            "Я помогаю с <b>авторизацией через Telegram</b> в Life Ops.\n\n"
            "<b>Доступные команды:</b>\n"
            "/start — главное меню\n"
            "/help — помощь\n"
            "/link — инструкция по входу",
            parse_mode="HTML",
        )

    @router.callback_query()
    async def button_handler(query: CallbackQuery) -> None:
        user = query.from_user
        callback_data = (query.data or "").strip()

        if callback_data == "link_help":
            await _safe_answer_callback_query(query)
            if query.message is not None:
                await query.message.edit_text(
                    _build_link_help_text(),
                    parse_mode="HTML",
                    reply_markup=build_help_only_keyboard(),
                )
            return

        if callback_data == "help":
            await _safe_answer_callback_query(query)
            if query.message is not None:
                await query.message.edit_text(
                    _build_help_text(),
                    parse_mode="HTML",
                    reply_markup=build_main_menu_keyboard(),
                )
            return

        match = REFRESH_CALLBACK_PATTERN.fullmatch(callback_data)
        if not match:
            await _safe_answer_callback_query(
                query,
                "❌ Некорректная команда.",
                show_alert=True,
            )
            return

        if user is None:
            await _safe_answer_callback_query(
                query,
                "❌ Не удалось определить пользователя.",
                show_alert=True,
            )
            return

        registration_session_id = int(match.group(1))

        try:
            result = auth_service.refresh_code_by_record(user, registration_session_id)
            await _safe_answer_callback_query(query, "Код обновлён")
            if query.message is not None:
                await query.message.edit_text(
                    _build_auth_code_text(result=result),
                    parse_mode="HTML",
                    reply_markup=build_code_keyboard(result.registration_session_id),
                )
        except ValidationError:
            await _safe_answer_callback_query(
                query,
                "❌ Некорректные данные запроса.",
                show_alert=True,
            )
        except NotFoundError:
            await _safe_answer_callback_query(
                query,
                "❌ Сессия не найдена или уже недоступна.",
                show_alert=True,
            )
        except ServiceError:
            await _safe_answer_callback_query(
                query,
                "❌ Ошибка при обновлении кода.",
                show_alert=True,
            )

    return router


def _build_auth_code_text(result: AuthCodeResult) -> str:
    return (
        f"<b>Код для входа в Life Ops:</b> <code>{result.code}</code>\n"
        "Не давайте код никому, даже если его требуют от имени Life Ops!\n\n"
        "❗️Этот код используется для входа в Ваш аккаунт в Life Ops. "
        "Он не может быть использован для чего-либо ещё.\n\n"
        "Если Вы не запрашивали код для входа, проигнорируйте это сообщение."
    )


def _build_link_help_text() -> str:
    return (
        "🔐 <b>Авторизация через Telegram в Life Ops</b>\n\n"
        "1. Откройте приложение <b>Life Ops</b>\n"
        "2. Перейдите в раздел <b>авторизации через Telegram</b>\n"
        "3. Нажмите кнопку входа через Telegram\n"
        "4. После перехода в бота получите код входа\n\n"
        "Введите код в приложении, чтобы завершить авторизацию."
    )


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


def _extract_start_arg(message: Message) -> Optional[str]:
    text = (message.text or "").strip()
    parts = text.split(maxsplit=1)
    if len(parts) < 2:
        return None
    arg = parts[1].strip()
    return arg or None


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
