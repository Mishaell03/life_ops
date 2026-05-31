from pydantic import BaseModel, Field

class CodeVerifRequest(BaseModel):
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
        examples=["ru"],
    )

class CodeVerifResponse(BaseModel):
    session: str = Field(
        examples=["24lsPl3AouvV8OkYtWpOpo"]
    )
    has_trusted_devices: bool = Field(
        examples=["true"]
    )
    is_new_account: bool = Field(
        examples=["false"]
    )

class DeviceRegister(BaseModel):
    public_key: str
    app_version: str
    device_name: str
    platform: str
