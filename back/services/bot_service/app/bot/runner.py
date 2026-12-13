import asyncio
import logging

from aiogram import Bot, Dispatcher
from aiogram.client.session.aiohttp import AiohttpSession
from aiogram.exceptions import TelegramConflictError, TelegramNetworkError

from app.bot.handlers.auth import build_auth_router
from app.bot.repositories.auth import AuthRepository
from app.bot.services.auth import AuthService
from app.core.config import BotConfig
from app.core.redis import build_redis
from app.core.network import ensure_proxy_isolation, wait_for_socks


logger = logging.getLogger(__name__)


async def run_bot(config: BotConfig) -> None:
    if config.use_proxy:
        try:
            ensure_proxy_isolation()
        except ValueError:
            logger.error("Unsafe proxy network configuration; check BOT_USE_PROXY and Docker Compose networks.")
            raise
    redis = build_redis(config)
    try:
        await redis.ping()
        service = AuthService(AuthRepository(redis), config.hmac_key)
        dispatcher = Dispatcher()
        dispatcher.include_router(build_auth_router(service))
        retry_delay = 5
        while True:
            session = AiohttpSession(
                proxy="socks5://xray:10808" if config.use_proxy else None,
                timeout=config.telegram_request_timeout_seconds,
            )
            bot = Bot(token=config.token, session=session)
            try:
                if config.use_proxy:
                    await wait_for_socks()
                logger.info("LifeOps Telegram bot is starting.")
                await bot.delete_webhook(drop_pending_updates=False)
                await dispatcher.start_polling(
                    bot,
                    polling_timeout=config.telegram_request_timeout_seconds,
                    allowed_updates=dispatcher.resolve_used_update_types(),
                    close_bot_session=False,
                )
                return
            except TelegramConflictError:
                logger.error("Another instance is polling with the same bot token.")
                raise SystemExit(1) from None
            except (TelegramNetworkError, OSError):
                logger.warning("Telegram connection is unavailable; retrying with the configured transport.")
            finally:
                await bot.session.close()
            await asyncio.sleep(retry_delay)
            retry_delay = min(retry_delay * 2, 60)
    finally:
        await redis.aclose()
