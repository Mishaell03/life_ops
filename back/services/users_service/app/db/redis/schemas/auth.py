from pydantic import BaseModel
from typing_extensions import Literal

# Telegram
class TgAuthChallenge(BaseModel):
    user_id: int
    code: str
    failed_attempts: int = 0

class TgAuthChallengeResponse(BaseModel):
    status: Literal[
        'success',
        'INVALID_CODE',
        'TOO_MANY_ATTEMPTS',
        'UNKNOWN_ERROR'
    ]
    user_id: int | None = None


# QR-code
class _DeviceTransfer(BaseModel):
    device_id: str | None = None
    public_key: str | None = None
    user_id: int | None = None
    salt: str | None = None
    encrypted_master_key: str | None = None
    nonce: str | None = None
    tag: str | None = None

class DeviceTransferChallenge(_DeviceTransfer):
    pass

class DeviceTransferDeviceIdChallenge(BaseModel):
    code: str

class CreateDeviceTransferResponse(BaseModel):
    status: Literal[
        'success',
        'reused',
        'UNKNOWN_ERROR',
        'DEVICE_TRANSFER_NOT_FOUND'
    ]
    code: str | None = None
    ttl_seconds: int | None = None

class UpdateDeviceTransferResponse(BaseModel):
    status: Literal[
        'success',
        'DEVICE_TRANSFER_NOT_FOUND',
        'RECOVERY_KEY_ALREADY_EXISTS',
        'UNKNOWN_ERROR',
    ]

class DeviceTransferResponse(_DeviceTransfer):
    status: Literal[
        'success',
        'INVALID_CODE',
        'UNKNOWN_ERROR'
    ]
    ttl_seconds: int | None = None
    pass


# Yandex
class YandexChallenge(BaseModel):
    device_id: str
    platform: str
    code_private: str
    language: str

class YandexDeviceChallenge(BaseModel):
    state: str

class YandexCreateResponse(BaseModel):
    status: Literal[
        'success',
        'reused',
        'UNKNOWN_ERROR',
    ]
    state: str | None = None
    code_public: str | None = None

class YandexGetResponse(BaseModel):
    status: Literal[
        'success',
        'INVALID_LOGIN',
        'UNKNOWN_ERROR',
    ]
    device_id: str | None = None
    platform: str | None = None
    code_private: str | None = None
    language: str | None = None
