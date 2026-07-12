import secrets
import logging
import json
from app.db.redis.models import (
    tg_auth_device_key,
    qr_auth_code_key,
    qr_auth_device_key,
    ya_auth_device_key,
    ya_auth_state_key,
)
from app.db.redis.schemas.auth import (
    TgAuthChallenge,
    TgAuthChallengeResponse,
    CreateDeviceTransferResponse,
    DeviceTransferChallenge,
    DeviceTransferDeviceIdChallenge,
    UpdateDeviceTransferResponse,
    DeviceTransferResponse,
    YandexChallenge,
    YandexCreateResponse,
    YandexDeviceChallenge,
    YandexGetResponse,
)
from app.api.v1.services.yandex.build import make_hash_code_verifier


# Telegram
async def create_tg_auth_challenge(
        redis,
        *,
        device_id: str,
        user_id: int,
        code: str,
        ttl_seconds: int = 900,
) -> TgAuthChallenge:
    """method for create Telegram code"""
    key = tg_auth_device_key(device_id)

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
    """method for verif Telegram code"""
    try:
        key = tg_auth_device_key(device_id)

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
        logging.error(f"Redis error verify_tg_auth_challenge: {e}")
        return TgAuthChallengeResponse(
            status='UNKNOWN_ERROR'
        )


# QR-code
async def create_qr_challenge(
        redis,
        *,
        device_id: str,
        public_key: str,
        ttl_seconds: int = 900,
        min_ttl_seconds: int = 200,
) -> CreateDeviceTransferResponse:
    """method for new device"""
    try:
        device_key = qr_auth_device_key(device_id)

        existing_json = await redis.get(device_key)

        if existing_json:
            existing_code = DeviceTransferDeviceIdChallenge.model_validate_json(existing_json).code
            code_key = qr_auth_code_key(existing_code)
            ttl = await redis.ttl(code_key)

            if ttl > min_ttl_seconds:
                return CreateDeviceTransferResponse(
                    status='reused',
                    code=existing_code,
                    ttl_seconds=ttl,
                )
            await redis.delete(code_key)

        code = secrets.token_urlsafe(10)
        code_key = qr_auth_code_key(code)

        challenge = DeviceTransferChallenge(
            device_id=device_id,
            public_key=public_key,
        )

        await redis.set(code_key, challenge.model_dump_json(), ex=ttl_seconds)

        device_challenge = DeviceTransferDeviceIdChallenge(code=code)
        await redis.set(device_key, device_challenge.model_dump_json(), ex=ttl_seconds)

        return CreateDeviceTransferResponse(
            status='success',
            code=code,
            ttl_seconds=ttl_seconds,
        )

    except Exception as e:
        logging.error(f"Redis error create_qr_challenge: {e}")
        return CreateDeviceTransferResponse(
            status='UNKNOWN_ERROR',
        )


async def update_qr_challenge(
        redis,
        *,
        code: str,
        salt: str,
        encrypted_master_key: str,
        nonce: str,
        tag: str,
        user_id: int,
        ttl_seconds: int = 60,
) -> UpdateDeviceTransferResponse:
    """method for login with old device"""
    try:
        key = qr_auth_code_key(code)
        challenge_json = await redis.get(key)

        if challenge_json is None:
            return UpdateDeviceTransferResponse(
                status='DEVICE_TRANSFER_NOT_FOUND',
            )

        challenge = DeviceTransferChallenge.model_validate_json(challenge_json)

        if challenge.salt or challenge.encrypted_master_key or challenge.nonce or challenge.tag:
            return UpdateDeviceTransferResponse(
                status='RECOVERY_KEY_ALREADY_EXISTS',
            )

        challenge.salt = salt
        challenge.encrypted_master_key = encrypted_master_key
        challenge.nonce = nonce
        challenge.tag = tag
        challenge.user_id = user_id

        await redis.set(
            key,
            challenge.model_dump_json(),
            ex=ttl_seconds,
        )

        await redis.publish(
            "device_transfer",
            json.dumps({
                "type": "DEVICE_TRANSFER_READY",
                "code": code
            }),
        )

        return UpdateDeviceTransferResponse(
            status='success'
        )

    except Exception as e:
        logging.error(f"Redis error update_qr_challenge: {e}")
        return UpdateDeviceTransferResponse(
            status='UNKNOWN_ERROR',
        )


async def get_qr_challenge(
        redis,
        *,
        code: str
) -> DeviceTransferResponse:
    """method for ws"""
    try:
        key = qr_auth_code_key(code)
        challenge_json = await redis.get(key)

        if challenge_json is None:
            return DeviceTransferResponse(
                status='INVALID_CODE',
            )

        challenge = DeviceTransferChallenge.model_validate_json(challenge_json)

        return DeviceTransferResponse(
            status='success',
            user_id=challenge.user_id,
            device_id=challenge.device_id,
            public_key=challenge.public_key,
            salt=challenge.salt,
            encrypted_master_key=challenge.encrypted_master_key,
            nonce=challenge.nonce,
            tag=challenge.tag,
        )

    except Exception as e:
        logging.error(f"Redis error update_qr_challenge: {e}")
        return DeviceTransferResponse(
            status='UNKNOWN_ERROR',
        )


async def delete_qr_challenge(
        redis,
        *,
        code: str,
        device_id: str
) -> None:
    """delete old code and device"""
    try:
        await redis.delete(qr_auth_code_key(code))
        await redis.delete(qr_auth_device_key(device_id))
    except Exception as e:
        logging.error(f"Redis error delete_qr_challenge: {e}")


# yandex
async def create_yandex_challenge(
        redis,
        *,
        device_id: str,
        platform: str,
        language: str,
        ttl_seconds: int = 600,
        min_ttl_seconds: int = 300,
) -> YandexCreateResponse:
    try:
        device_key = ya_auth_device_key(device_id)
        challenge_device_json = await redis.get(device_key)
        if challenge_device_json:
            ttl = await redis.ttl(device_key)
            challenge_device = YandexDeviceChallenge.model_validate_json(challenge_device_json)

            device_id_state = challenge_device.state
            state_key = ya_auth_state_key(device_id_state)
            state_json = await redis.get(state_key)

            if state_json and ttl >= min_ttl_seconds:
                state = YandexChallenge.model_validate_json(state_json)

                code_public = make_hash_code_verifier(code_verifier=state.code_private)

                return YandexCreateResponse(
                    status='reused',
                    state=device_id_state,
                    code_public=code_public,
                )

            await redis.delete(device_key)
            await redis.delete(state_key)

        state = secrets.token_urlsafe(32)
        state_key = ya_auth_state_key(state)
        code_private = secrets.token_urlsafe(64)
        code_public = make_hash_code_verifier(code_private)

        challenge_device = YandexDeviceChallenge(
            state=state,
        )

        challenge = YandexChallenge(
            device_id = device_id,
            platform = platform,
            code_private = code_private,
            language = language,
        )

        await redis.set(
            device_key,
            challenge_device.model_dump_json(),
            ex=ttl_seconds,
        )

        await redis.set(
            state_key,
            challenge.model_dump_json(),
            ex=ttl_seconds,
        )

        return YandexCreateResponse(
            status='success',
            state=state,
            code_public=code_public,
        )

    except Exception as e:
        logging.error(f"Redis error create_yandex_challenge: {e}")
        return YandexCreateResponse(
            status='UNKNOWN_ERROR',
        )


async def get_yandex_challenge(
        redis,
        *,
        state: str,
) -> YandexGetResponse:

    try:
        state_key = ya_auth_state_key(state)
        state_json = await redis.get(state_key)

        if not state_json:
            return YandexGetResponse(
                status='INVALID_LOGIN',
            )

        challenge_state = YandexChallenge.model_validate_json(state_json)

        await redis.delete(ya_auth_device_key(challenge_state.device_id))
        await redis.delete(state_key)

        return YandexGetResponse(
            status='success',
            device_id=challenge_state.device_id,
            platform=challenge_state.platform,
            code_private=challenge_state.code_private,
            language=challenge_state.language,
        )

    except Exception as e:
        logging.error(f"Redis error get_yandex_challenge: {e}")
        return YandexGetResponse(
            status='UNKNOWN_ERROR',
        )