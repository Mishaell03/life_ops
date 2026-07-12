from typing import Literal, Any
from pydantic import BaseModel

class YandexGetTokenResponse(BaseModel):
    status: Literal[
        "success",
        "CODE_EXPIRED",
        "INVALID_CODE",
        "HTTP_ERROR",
        "TIMEOUT",
        "UNKNOWN_ERROR",
    ]
    access_token: str | None = None

class YandexGetProfileResponse(BaseModel):
    status: Literal[
        'success',
        'TIMEOUT',
        'HTTP_ERROR',
        'UNKNOWN_ERROR',
    ]
    data: dict[str, Any]