from pydantic import BaseModel, Field


class LoginRequest(BaseModel):
    code: str = Field(min_length=4, max_length=4)
    device_id: str = Field(min_length=1, max_length=255)
    public_key: str = Field(min_length=1)


class LoginResponse(BaseModel):
    session: str
    user_id: int
    name: str | None
    is_admin: bool
    is_blocked: bool
