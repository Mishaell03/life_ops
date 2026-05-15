from aiogram.types import InlineKeyboardButton, InlineKeyboardMarkup


def build_main_menu_keyboard() -> InlineKeyboardMarkup:
    return InlineKeyboardMarkup(
        inline_keyboard=[
            [InlineKeyboardButton(text="🔐 Как войти через Telegram", callback_data="link_help")],
            [InlineKeyboardButton(text="❓ Помощь", callback_data="help")],
        ]
    )


def build_code_keyboard(registration_session_id: int) -> InlineKeyboardMarkup:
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


def build_help_only_keyboard() -> InlineKeyboardMarkup:
    return InlineKeyboardMarkup(
        inline_keyboard=[
            [InlineKeyboardButton(text="❓ Помощь", callback_data="help")]
        ]
    )
