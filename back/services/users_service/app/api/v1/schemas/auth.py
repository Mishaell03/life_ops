from typing import Literal
from pydantic import BaseModel, Field

BASE64_PATTERN = r"^[A-Za-z0-9+/]+={0,2}$"

# общие локальные классы для наследованя
class _Login(BaseModel):
    device_id: str = Field(
        ...,
        pattern=r'^[a-zA-Z0-9_-]+$',
        min_length=8,
        max_length=64,
        examples=["device_abc123"],
    )

    language: str = Field(
        ...,
        pattern=r"^[a-z]{2,3}$",
        max_length=3,
        examples=["ru"],
    )

class _LoginPublicKey(_Login):
    public_key: str = Field(
        ...,
        pattern=r"^[A-Za-z0-9+/=]+$",
        min_length=44,
        max_length=2048,
        examples=[
            "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA7"
        ],
    )

class _LoginSession(BaseModel):
    session: str = Field(
        examples=["24lsPl3AouvV8OkYtWpOpo"]
    )
    has_trusted_devices: bool = Field(
        examples=["true"]
    )
    is_new_account: bool = Field(
        examples=["false"]
    )


# ТЕЛЕГРАМ
class CodeVerifRequest(_LoginPublicKey):
    code: str = Field(
        ...,
        pattern=r"^\d{4}$",
        min_length=4,
        max_length=4,
        examples=["1234"],
    )


class CodeVerifResponse(_LoginSession):
    pass

# QR КОД
# (creating)
class QrCodeRequest(_LoginPublicKey):
    pass

class QrCodeResponse(BaseModel):
    code: str = Field(
        ...,
        pattern=r"^[A-Za-z0-9_-]{1,22}$",
        examples=['24ls2P3l3A2o3u']
    )
    expires_in: int = Field(
        ...,
        examples=[1200]
    )

# (response data)
class DeviceTransferRequest(BaseModel):
    code: str = Field(
        ...,
        pattern=r"^[A-Za-z0-9_-]{1,22}$",
        examples=['24ls2P3l3A2o3u']
    )
    salt: str = Field(
        ...,
        min_length=24,
        max_length=128,
        pattern=BASE64_PATTERN,
        examples=["c2FsdF8xMjM0NTY3ODkwMTIzNA=="],
        description="Base64 encoded salt",
    )
    encrypted_master_key: str = Field(
        ...,
        min_length=32,
        max_length=2048,
        pattern=BASE64_PATTERN,
        examples=["ZW5jcnlwdGVkX21hc3Rlcl9rZXlfMTIzNDU2Nzg5MDEyMzQ1Njc4OTA="],
        description="Base64 encoded encrypted master key",
    )
    nonce: str = Field(
        ...,
        min_length=16,
        max_length=128,
        pattern=BASE64_PATTERN,
        examples=["bm9uY2VfMTIzNDU2"],
        description="Base64 encoded AES-GCM nonce",
    )
    tag: str = Field(
        ...,
        min_length=16,
        max_length=128,
        pattern=BASE64_PATTERN,
        examples=["dGFnXzEyMzQ1Njc4OTAxMjM0NQ=="],
        description="Base64 encoded AES-GCM authentication tag",
    )

class DeviceTransferResponse(BaseModel):
    success: bool = Field(
        ...,
        examples=[True]
    )

# Яндек - наш любимый, обожаемый и лучшмй сервис (патриот слушает)
class YandexCreatLinkRequest(_Login):
    platform: Literal["android", "ios", "web", "windows", "linux", "macos"]

class YandexCreatLinkResponse(BaseModel):
    link: str = Field(
        examples=["https://yandex.com"]
    )

class YandexLoginCallbackRequest(_LoginPublicKey):
    code: str = Field(
        ...,
        min_length=5,
        max_length=512,
        examples=["uye6wbuvdvx3rh3h"]
    )
    state: str = Field(
        ...,
        min_length=10,
        max_length=2048,
        examples=["eyJhbGciOiJIUzI1NiIsInR5.e..."]
    )

class YandexLoginCallbackResponse(_LoginSession):
    pass
