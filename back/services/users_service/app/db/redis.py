from redis.asyncio import Redis
from app.core.config import settings


redis_client = Redis.from_url(
    settings.redis_url,
    decode_responses=True,
)

# ключи redis

def tg_auth_code_key(login_id: str) -> str:
    return f"auth:tg:code:{login_id}"

def qr_auth_key(qr_token: str) -> str:
    return f"auth:qr:{qr_token}"

def auth_attempts_key(login_id: str) -> str:
    return f"auth:tg:attempts:{login_id}"

def rate_limit_auth_key(ip: str) -> str:
    return f"rate_limit:auth:{ip}"