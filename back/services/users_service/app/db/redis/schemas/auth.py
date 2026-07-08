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
class DeviceTransferChallenge(BaseModel):
    device_id: str
    public_key: str
    user_id: int | None = None
    salt: str | None = None
    encrypted_master_key: str | None = None
    nonce: str | None = None
    tag: str | None = None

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