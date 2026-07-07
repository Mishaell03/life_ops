from app.db.redis.models import tg_auth_code_key
from app.db.redis.schemas.auth import (
    TgAuthChallenge,
    TgAuthChallengeResponse
)

async def create_tg_auth_challenge(
        redis,
        *,
        device_id: str,
        user_id: int,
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
        challenge.model_dump_json(),
        ex=ttl_seconds,
    )

    return challenge

async def verify_tg_auth_challenge(
        redis,
        *,
        device_id: str,
        code: str,
        max_attempts: int = 5,
) -> TgAuthChallengeResponse:
    try:
        key = tg_auth_code_key(device_id)

        challenge_json = await redis.get(key)

        if challenge_json is None:
            return TgAuthChallengeResponse(
                status='INVALID_CODE',
            )

        challenge = TgAuthChallenge.model_validate_json(challenge_json)

        if challenge.failed_attempts >= max_attempts:
            await redis.delete(key)
            return TgAuthChallengeResponse(
                status='TOO_MANY_ATTEMPTS',
                user_id=challenge.user_id
            )

        if challenge.code != code:
            challenge.failed_attempts += 1
            if challenge.failed_attempts >= max_attempts:
                await redis.delete(key)
            else:
                await redis.set(key, challenge.model_dump_json(), keepttl=True)

            return TgAuthChallengeResponse(
                    status='TOO_MANY_ATTEMPTS' if challenge.failed_attempts >= max_attempts else 'INVALID_CODE',
                    user_id=challenge.user_id
                )

        await redis.delete(key)

        return TgAuthChallengeResponse(
            status='success',
            user_id=challenge.user_id
        )
    except Exception as e:
        logger.error(f"Redis error verify_tg_auth_challenge: {e}")
        return TgAuthChallengeResponse(
            status='UNKNOWN_ERROR'
        )