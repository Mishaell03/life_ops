import logging

from aiogram import F, Router
from aiogram.enums import ChatType
from aiogram.exceptions import (
    TelegramAPIError, TelegramBadRequest, TelegramEntityTooLarge, TelegramForbiddenError,
    TelegramNotFound, TelegramRetryAfter, TelegramUnauthorizedError,
)
from aiogram.filters import Command
from aiogram.types import CallbackQuery, ErrorEvent, Message

from app.bot import messages
from app.bot.keyboards.auth import build_auth_code_keyboard, build_help_keyboard, build_main_menu_keyboard
from app.bot.services.auth import AuthService, ServiceError, ValidationError


logger = logging.getLogger(__name__)


async def safe_answer(message: Message, text: str, **kwargs) -> None:
    try:
        await message.answer(text, parse_mode="HTML", **kwargs)
    except TelegramAPIError:
        # Telegram exceptions may include the outgoing authorization code.
        logger.warning("Unable to deliver a Telegram response.")


async def handle_start(message: Message, auth_service: AuthService) -> None:
    user = message.from_user
    if (message.chat.type != ChatType.PRIVATE or user is None or user.is_bot
            or user.id <= 0 or message.chat.id != user.id or message.sender_chat is not None):
        await safe_answer(message, messages.PRIVATE_ONLY)
        return

    parts = (message.text or "").split(maxsplit=1)
    if len(parts) == 1:
        await safe_answer(message, messages.welcome(user.first_name), reply_markup=build_main_menu_keyboard())
        return

    try:
        result = await auth_service.issue_code_for_device(user.id, parts[1].strip())
    except ValidationError:
        await safe_answer(message, messages.INVALID_LINK)
        return
    except ServiceError:
        logger.warning("Telegram authorization storage is unavailable.")
        await safe_answer(message, messages.UNAVAILABLE)
        return

    if result.status != "issued":
        await safe_answer(message, messages.limited(result.status, result.retry_after))
        return

    try:
        await message.answer(
            messages.auth_code(result.code), parse_mode="HTML", protect_content=False,
            reply_markup=build_auth_code_keyboard(result.code),
        )
    except (TelegramBadRequest, TelegramEntityTooLarge, TelegramForbiddenError,
            TelegramNotFound, TelegramRetryAfter, TelegramUnauthorizedError):
        logger.warning("Telegram rejected an authorization code message.")
        try:
            await auth_service.cancel_delivery(result, user.id)
        except ServiceError:
            logger.warning("Unable to cancel an undelivered Telegram challenge; it will expire.")
        await safe_answer(message, messages.DELIVERY_FAILED)
    except TelegramAPIError:
        # Network/server failures and unknown API errors may follow successful delivery.
        # Keep the challenge usable; never log exception/request objects containing codes.
        logger.warning("Telegram authorization code delivery is uncertain; the challenge remains active.")
        await safe_answer(message, messages.DELIVERY_UNCERTAIN)


def build_auth_router(auth_service: AuthService) -> Router:
    router = Router(name="telegram_auth")

    @router.message(Command("start"))
    async def start_handler(message: Message) -> None:
        await handle_start(message, auth_service)

    @router.callback_query(F.data.in_({"help", "link_help", "main_menu"}))
    async def callback_handler(query: CallbackQuery) -> None:
        await query.answer()
        if not isinstance(query.message, Message) or query.message.chat.type != ChatType.PRIVATE:
            return
        if query.data == "main_menu":
            text = messages.welcome(query.from_user.first_name)
            keyboard = build_main_menu_keyboard()
        else:
            text = messages.HELP if query.data == "help" else messages.LINK_HELP
            keyboard = build_help_keyboard()
        await query.message.edit_text(text, parse_mode="HTML", reply_markup=keyboard)

    @router.message(Command("help"))
    async def help_handler(message: Message) -> None:
        await safe_answer(message, messages.HELP, reply_markup=build_main_menu_keyboard())

    @router.message(F.text & ~F.text.startswith("/"))
    async def text_fallback_handler(message: Message) -> None:
        await safe_answer(message, "Используйте приложение <b>LifeOps</b> для входа через Telegram.")

    @router.errors()
    async def error_handler(event: ErrorEvent) -> bool:
        # Do not log event/exception objects: they can contain payloads or codes.
        logger.error("Unable to process a Telegram update.")
        if event.update.message is not None:
            await safe_answer(event.update.message, messages.UNAVAILABLE)
        return True

    return router
