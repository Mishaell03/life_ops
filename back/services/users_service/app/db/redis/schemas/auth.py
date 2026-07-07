from pydantic import BaseModel
from typing_extensions import Literal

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