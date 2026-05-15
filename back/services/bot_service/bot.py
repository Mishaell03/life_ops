import logging

from app.bot.runner import build_bot
from app.core.config import BotConfig


logging.basicConfig(
    format="%(asctime)s - %(name)s - %(levelname)s - %(message)s",
    level=logging.INFO,
)


def main() -> None:
    try:
        config = BotConfig.from_env()
    except ValueError as exc:
        print(f"Ошибка конфигурации: {exc}")
        return

    bot = build_bot(config)
    bot.run()


if __name__ == "__main__":
    main()
