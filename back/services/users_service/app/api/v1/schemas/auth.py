from pydantic import BaseModel, Field


class CodeVerif(BaseModel):
    device_id: str = Field(
        ...,
        pattern=r'^[a-zA-Z0-9_-]+$',
        min_length=8,
        max_length=64,
        examples=["device_abc123"],
    )
    code: str = Field(
        ...,
        pattern=r"^\d{4}$",
        min_length=4,
        max_length=4,
        examples=["1234"],
    )
    language: str = Field(
        ...,
        pattern=r"^[a-z]{2,3}$",
        max_length=3,
        examples=["en"],
    )


class CodeVerifResponse(BaseModel):
    session: str = Field(
        examples=["kdfjshfkjdshfkjdshfkjdshf"]
    )


class RecoveryKey(BaseModel):
    session: str
    # user_recovery_keys
    salt: bytes
    encrypted_master_key: bytes
    nonce: bytes
    tag: bytes
    # registration_sessions
    public_key: str
    app_version: str
    device_name: str
    platform: str
