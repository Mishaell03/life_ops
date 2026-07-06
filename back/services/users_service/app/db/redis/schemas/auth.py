from pydantic import BaseModel

class TgAuthChallenge(BaseModel):
    user_id: int
    code: str
    failed_attempts: int = 0
