from dataclasses import dataclass

from redis.asyncio import Redis


PREFIX = "auth:tg:"
CHALLENGE_TTL = 300
COOLDOWN_SECONDS = 60
RATE_WINDOW_SECONDS = 3600
RATE_LIMIT = 5

# Redis time and sliding windows enforce at most five issues in any hour.
ISSUE_SCRIPT = """
if redis.call('EXISTS', KEYS[1]) == 1 then
    return {'active', redis.call('TTL', KEYS[1])}
end
local cooldown = math.max(redis.call('PTTL', KEYS[2]), redis.call('PTTL', KEYS[3]))
if cooldown >= 0 then return {'cooldown', math.max(1, math.ceil(cooldown / 1000))} end
local clock = redis.call('TIME')
local now = tonumber(clock[1]) * 1000 + math.floor(tonumber(clock[2]) / 1000)
local cutoff = now - tonumber(ARGV[5]) * 1000
redis.call('ZREMRANGEBYSCORE', KEYS[4], '-inf', cutoff)
redis.call('ZREMRANGEBYSCORE', KEYS[5], '-inf', cutoff)
local device_count = redis.call('ZCARD', KEYS[4])
local account_count = redis.call('ZCARD', KEYS[5])
if device_count >= tonumber(ARGV[6]) or account_count >= tonumber(ARGV[6]) then
    local wait = 0
    for i = 4, 5 do
        if redis.call('ZCARD', KEYS[i]) >= tonumber(ARGV[6]) then
            local oldest = redis.call('ZRANGE', KEYS[i], 0, 0, 'WITHSCORES')
            wait = math.max(wait, math.ceil((tonumber(oldest[2]) - cutoff) / 1000))
        end
    end
    return {'rate', wait}
end
redis.call('HSET', KEYS[1], 'telegram_id', ARGV[1], 'code_hash', ARGV[2], 'attempts', 0, 'issuance_id', ARGV[7])
redis.call('EXPIRE', KEYS[1], ARGV[3])
redis.call('SET', KEYS[2], '1', 'EX', ARGV[4])
redis.call('SET', KEYS[3], '1', 'EX', ARGV[4])
redis.call('ZADD', KEYS[4], now, ARGV[7])
redis.call('ZADD', KEYS[5], now, ARGV[7])
redis.call('EXPIRE', KEYS[4], ARGV[5])
redis.call('EXPIRE', KEYS[5], ARGV[5])
return {'issued', ARGV[3]}
"""

# Delivery failures never refund rate limits or delete a newer challenge.
CANCEL_SCRIPT = """
if redis.call('HGET', KEYS[1], 'issuance_id') == ARGV[1]
    and redis.call('HGET', KEYS[1], 'telegram_id') == ARGV[2] then
    return redis.call('DEL', KEYS[1])
end
return 0
"""


def challenge_key(device_id: str, thumbprint: str) -> str:
    return f"{PREFIX}device:{device_id}:{thumbprint}"


def issuance_keys(device_id: str, thumbprint: str, telegram_id: int) -> list[str]:
    return [
        challenge_key(device_id, thumbprint),
        f"{PREFIX}cooldown:device:{device_id}",
        f"{PREFIX}cooldown:account:{telegram_id}",
        f"{PREFIX}rate:device:{device_id}",
        f"{PREFIX}rate:account:{telegram_id}",
    ]


@dataclass(frozen=True)
class IssueResult:
    status: str
    retry_after: int


class AuthRepository:
    def __init__(self, redis: Redis):
        self.redis = redis

    async def create(self, device_id: str, thumbprint: str, telegram_id: int, code_hash: str,
                     issuance_id: str) -> IssueResult:
        result = await self.redis.eval(
            ISSUE_SCRIPT, 5, *issuance_keys(device_id, thumbprint, telegram_id),
            str(telegram_id), code_hash, CHALLENGE_TTL, COOLDOWN_SECONDS,
            RATE_WINDOW_SECONDS, RATE_LIMIT, issuance_id,
        )
        return IssueResult(str(result[0]), max(1, int(result[1])))

    async def cancel(self, key: str, issuance_id: str, telegram_id: int) -> None:
        await self.redis.eval(CANCEL_SCRIPT, 1, key, issuance_id, str(telegram_id))
