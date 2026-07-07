import asyncio
from redis.asyncio import Redis

from app.core.config import settings
from app.db.redis.challenges.auth import create_tg_auth_challenge

# Задай свои значения
DEVICE_ID = "device_abc123"
USER_ID = 1000000
CODE = "1234"


async def main():
    redis = Redis.from_url(settings.redis_url, decode_responses=True)

    try:
        await redis.ping()

        challenge = await create_tg_auth_challenge(
            redis=redis,
            device_id=DEVICE_ID,
            user_id=USER_ID,
            code=CODE,
            ttl_seconds=900,
        )

        print(f"✅ Код создан: {challenge}")

    finally:
        await redis.close()


if __name__ == "__main__":
    asyncio.run(main())