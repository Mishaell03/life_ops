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
    ]
    code: str | None = None
    ttl_seconds: int | None = None

class DeviceTransferDataResponse(BaseModel):
    status: Literal[
        'success',
    ]
    code: str
    device_id: str
    public_key: str
    ttl_seconds: int
    salt: str | None = None
    encrypted_master_key: str | None = None
    nonce: str | None = None
    tag: str | None = None
