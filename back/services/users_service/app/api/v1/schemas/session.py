from pydantic import BaseModel, Field
from typing import Literal


class DeviceRequest(BaseModel):
    app_version: str = Field(
        ...,
        max_length=32,
        pattern=r"^[A-Za-z0-9_-]+$",
        examples=['1.0.0']
    )
    device_name: str = Field(
        ...,
        min_length=3,
        max_length=32,
        pattern=r"^[A-Za-z0-9_-]+$",
        examples=['COMPUTER_OLEGA']
    )
    platform: Literal["android", "ios", "web", "windows", "linux", "macos"]


class DeviceResponse(BaseModel):
    success: bool = Field(
        ...,
        examples=[True],
    )


class SessionRequest(BaseModel):
    app_version: str = Field(
        ...,
        max_length=32,
        pattern=r"^[A-Za-z0-9_-]+$",
        examples=['1.0.0']
    )
    device_name: str = Field(
        ...,
        min_length=3,
        max_length=32,
        pattern=r"^[A-Za-z0-9_-]+$",
        examples=['COMPUTER_OLEGA']
    )


class SessionResponse(BaseModel):
    is_session_need_update: bool = Field(
        ...,
        examples=[True],
    )
    is_updated: bool = Field(
        ...,
        examples=[True]
    )
    release_notes: str | None = Field(
        ...,
        examples=['Мы тщательно исправили все обнаруженные ошибки']
    )

class RefreshSessionResponse(BaseModel):
    session: str = Field(
        ...,
        pattern=r"^[A-Za-z0-9_-]+$",
        examples=['4sQQ3R-XH91rYAbOsDcsnHsxBzIAWS4ZYkV7KIzHvzY']
    )