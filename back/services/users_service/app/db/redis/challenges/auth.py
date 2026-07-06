from app.db.redis.models import tg_auth_code_key
from app.db.redis.schemas.auth import TgAuthChallenge

async def create_tg_auth_change(
        redis,
        *,
        device_id: str,
        user_id: str,
        code: str,
        ttl_seconds: int = 900,
) -> TgAuthChallenge:
    key = tg_auth_code_key(device_id)

    challenge = TgAuthChallenge(
        user_id=user_id,
        code=code,
        failed_attempts=0
    )

    await redis.set(
        key,
        challenge,
        ex=ttl_seconds,
    )

    return challenge