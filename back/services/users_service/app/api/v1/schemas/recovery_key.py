from pydantic import BaseModel, Field

BASE64_PATTERN = r"^[A-Za-z0-9+/]+={0,2}$"

class RecoveryKeyRequest(BaseModel):
    salt: str = Field(
        ...,
        min_length=24,
        max_length=128,
        pattern=BASE64_PATTERN,
        examples=["bXlfc2FsdF8xMjM0NTY="],
        description="Base64 encoded salt",
    )

    encrypted_master_key: str = Field(
        ...,
        min_length=32,
        max_length=2048,
        pattern=BASE64_PATTERN,
        examples=["ZW5jcnlwdGVkX21hc3Rlcl9rZXk="],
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
        examples=["YXV0aF90YWdfMTIzNDU2"],
        description="Base64 encoded AES-GCM authentication tag",
    )


class RecoveryKeyResponse(BaseModel):
    success: bool = Field(
        ...,
        examples=[True],
    )
