import asyncio
import logging

from app.bot.runner import run_bot
from app.core.config import BotConfig


class ExternalErrorFilter(logging.Filter):
    def filter(self, record: logging.LogRecord) -> bool:
        if record.exc_info or (
            record.name.startswith(("aiogram", "aiohttp", "redis")) and record.levelno >= logging.WARNING
        ):
            record.msg = "External service request failed."
            record.args = ()
            record.exc_info = None
            record.exc_text = None
        return True


def main() -> None:
    handler = logging.StreamHandler()
    handler.addFilter(ExternalErrorFilter())
    handler.setFormatter(logging.Formatter("%(asctime)s - %(name)s - %(levelname)s - %(message)s"))
    logging.basicConfig(level=logging.INFO, handlers=[handler])
    try:
        config = BotConfig.from_env()
    except ValueError as error:
        # Configuration errors contain variable names/instructions, never values.
        logging.getLogger(__name__).error("Bot configuration error: %s", error)
        raise SystemExit(1) from None
    try:
        asyncio.run(run_bot(config))
    except KeyboardInterrupt:
        pass
    except Exception:
        # Never print tokens, connection strings or Telegram request bodies.
        logging.getLogger(__name__).error("Bot startup failed. Check configuration and service availability.")
        raise SystemExit(1) from None


if __name__ == "__main__":
    main()
