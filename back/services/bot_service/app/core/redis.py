from redis.asyncio import Redis

from app.core.config import BotConfig


def build_redis(config: BotConfig) -> Redis:
    return Redis(
        host=config.redis_host,
        port=config.redis_port,
        db=config.redis_db,
        username=config.redis_username,
        password=config.redis_password,
        ssl=config.redis_ssl,
        decode_responses=True,
        socket_connect_timeout=5,
        socket_timeout=5,
        max_connections=20,
        # Do not retry issuance after an ambiguous write timeout.
        retry_on_timeout=False,
    )
