from aiogram.types import CopyTextButton, InlineKeyboardButton, InlineKeyboardMarkup


def build_auth_code_keyboard(code: str) -> InlineKeyboardMarkup:
    return InlineKeyboardMarkup(
        inline_keyboard=[[
            InlineKeyboardButton(text="📋 Скопировать код", copy_text=CopyTextButton(text=code))
        ]]
    )


def build_main_menu_keyboard() -> InlineKeyboardMarkup:
    return InlineKeyboardMarkup(
        inline_keyboard=[
            [
                InlineKeyboardButton(
                    text="🔐 Как войти через Telegram",
                    callback_data="link_help",
                )
            ],
            [
                InlineKeyboardButton(
                    text="❓ Помощь",
                    callback_data="help",
                )
            ],
        ]
    )


def build_help_keyboard() -> InlineKeyboardMarkup:
    return InlineKeyboardMarkup(
        inline_keyboard=[
            [
                InlineKeyboardButton(
                    text="⬅ Назад",
                    callback_data="main_menu",
                )
            ]
        ]
    )
