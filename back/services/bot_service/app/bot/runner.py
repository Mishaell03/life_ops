import asyncio
import logging
from typing import Optional

from aiogram import Bot, Dispatcher
from aiogram.client.session.aiohttp import AiohttpSession
from aiogram.exceptions import TelegramConflictError, TelegramNetworkError

from app.bot.handlers.auth import build_auth_router
from app.bot.repositories.auth import AuthRepository
from app.bot.services.auth import AuthService
from app.core.config import BotConfig


logger = logging.getLogger(__name__)


class LifeOpsBot:
    def __init__(self, config: BotConfig, auth_service: AuthService):
        self.config = config
        self.dispatcher = Dispatcher()
        self.dispatcher.include_router(build_auth_router(auth_service))

    async def _run_polling(self) -> None:
        retry_delay_seconds = 5
        max_retry_delay_seconds = 60

        while True:
            session: Optional[AiohttpSession] = None
            if self.config.proxy_url:
                session = AiohttpSession(proxy=self.config.proxy_url)
                logger.info("Telegram bot proxy enabled: %s", self.config.proxy_url)

            bot = Bot(token=self.config.token, session=session)

            try:
                logger.info("Life Ops bot is starting...")
                bot_info = await bot.get_me()
                logger.info("Connected to Telegram bot @%s", bot_info.username)
                await bot.delete_webhook(drop_pending_updates=True)
                await self.dispatcher.start_polling(
                    bot,
                    polling_timeout=self.config.telegram_request_timeout_seconds,
                    allowed_updates=self.dispatcher.resolve_used_update_types(),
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


def build_bot(config: BotConfig) -> LifeOpsBot:
    auth_service = AuthService(
        repository=AuthRepository(),
        code_ttl_minutes=config.code_ttl_minutes,
    )
    return LifeOpsBot(config=config, auth_service=auth_service)
