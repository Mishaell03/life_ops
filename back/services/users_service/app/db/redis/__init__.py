from redis.asyncio import Redis
from app.core import redis as redis_module


async def get_redis() -> Redis:
    if redis_module.redis_client is None:
        raise RuntimeError("Redis not initialized")
    return redis_module.redis_client