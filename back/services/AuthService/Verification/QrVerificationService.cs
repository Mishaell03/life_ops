using System.Net;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using AuthService.Models.Auth;
using AuthService.Security;
using Shared.Infrastructure.Errors;
using Shared.Web.Security.DPoP;
using StackExchange.Redis;

namespace AuthService.Verification;

public sealed class QrVerificationService(IConnectionMultiplexer redis)
{
    public const int TtlSeconds = 120;
    public const int ConnectionSeconds = 135;
    public const string CryptoVersion = "ecdh-x25519-hkdf-aes-gcm-v1";
    private const string Prefix = "auth:qr:challenge:";
    private const string GlobalConnections = "auth:qr:connections:all";
    public static RedisChannel Channel(string id) => RedisChannel.Literal("auth:qr:notify:" + id);
    public static string NewId() => JwkThumbprint.Encode(RandomNumberGenerator.GetBytes(32));
    public static string IpKey(IPAddress? ip) => "auth:qr:connections:ip:" + ClientNetworkKey.Hash(ip);
    private static string KeyConnections(string jkt) => "auth:qr:connections:jkt:" + jkt;

    // Authenticated identity only; changing challenge IDs or sessions cannot bypass the user quota.
    public async Task LimitApprovalAsync(QrApprover approver)
    {
        const string script = """
            if tonumber(redis.call('GET', KEYS[1]) or '0') >= 30 or
               tonumber(redis.call('GET', KEYS[2]) or '0') >= 10 then return 0 end
            for i = 1, 2 do
                if redis.call('INCR', KEYS[i]) == 1 then redis.call('EXPIRE', KEYS[i], 60) end
            end
            return 1
            """;
        var result = await redis.GetDatabase().ScriptEvaluateAsync(script,
            ["auth:qr:approve:user:" + approver.UserId.ToString("D"),
                "auth:qr:approve:session:" + approver.SessionId.ToString("D")], []);
        if ((long)result != 1) throw new BackendException("TOO_MANY_REQUESTS");
    }

    public async Task AcquireConnectionAsync(string lease, IPAddress? ip)
    {
        const string script = """
            local t = redis.call('TIME')
            local now = t[1] * 1000 + math.floor(t[2] / 1000)
            for i = 1, 2 do redis.call('ZREMRANGEBYSCORE', KEYS[i], '-inf', now) end
            if redis.call('ZCARD', KEYS[1]) >= 2000 or redis.call('ZCARD', KEYS[2]) >= 10 or
               tonumber(redis.call('GET', KEYS[3]) or '0') >= 30 then return 0 end
            if redis.call('INCR', KEYS[3]) == 1 then redis.call('EXPIRE', KEYS[3], 60) end
            for i = 1, 2 do
                redis.call('ZADD', KEYS[i], now + 135000, ARGV[1])
                redis.call('EXPIRE', KEYS[i], 136)
            end
            return 1
            """;
        var result = await redis.GetDatabase().ScriptEvaluateAsync(script,
            [GlobalConnections, IpKey(ip), "auth:qr:handshakes:ip:" + ClientNetworkKey.Hash(ip)], [lease]);
        if ((long)result != 1) throw new BackendException("TOO_MANY_REQUESTS");
    }

    public async Task<QrPayload> CreateAsync(string lease, QrInitialization request, byte[] thumbprint)
    {
        if (request.DeviceId == Guid.Empty || request.Language is not ("ru" or "en") || thumbprint.Length != 32 ||
            !ValidPublicKey(request.RecipientPublicKey)) throw new BackendException("BAD_REQUEST");
        var id = NewId();
        var jkt = JwkThumbprint.Encode(thumbprint);
        const string script = """
            local t = redis.call('TIME')
            local now = t[1] * 1000 + math.floor(t[2] / 1000)
            local expires = redis.call('ZSCORE', KEYS[4], ARGV[1])
            if not expires or tonumber(expires) <= now then return -2 end
            redis.call('ZREMRANGEBYSCORE', KEYS[2], '-inf', now)
            if redis.call('ZCARD', KEYS[2]) >= 2 or tonumber(redis.call('GET', KEYS[3]) or '0') >= 5 then return -1 end
            if redis.call('EXISTS', KEYS[1]) == 1 then return -2 end
            if redis.call('INCR', KEYS[3]) == 1 then redis.call('EXPIRE', KEYS[3], 60) end
            redis.call('ZADD', KEYS[2], expires, ARGV[1])
            redis.call('EXPIRE', KEYS[2], 136)
            redis.call('HSET', KEYS[1], 'state', 'pending', 'owner', ARGV[1],
                'device_id', ARGV[2], 'jkt', ARGV[3], 'recipient', ARGV[4], 'language', ARGV[5])
            redis.call('EXPIRE', KEYS[1], 120)
            return 1
            """;
        var result = await redis.GetDatabase().ScriptEvaluateAsync(script,
            [Prefix + id, KeyConnections(jkt), "auth:qr:rate:jkt:" + jkt, GlobalConnections],
            [lease, request.DeviceId.ToString("D"), jkt, request.RecipientPublicKey, request.Language]);
        if ((long)result == -1) throw new BackendException("TOO_MANY_REQUESTS");
        if ((long)result != 1) throw new BackendException("SERVICE_UNAVAILABLE");
        return new(id, request.DeviceId, jkt, request.RecipientPublicKey, CryptoVersion);
    }

    public async Task ApproveAsync(QrApprover approver, QrApprovalRequest request)
    {
        ValidateApproval(request);
        const string script = """
            local state = redis.call('HGET', KEYS[1], 'state')
            if not state then return -1 end
            if redis.call('HGET', KEYS[1], 'recipient') ~= ARGV[1] then return -2 end
            if state ~= 'pending' then return -3 end
            redis.call('HSET', KEYS[1], 'state', 'approved', 'user_id', ARGV[2],
                'approver_session', ARGV[3], 'approver_jkt', ARGV[4], 'envelope', ARGV[5])
            redis.call('PUBLISH', ARGV[6], 'approved')
            return 1
            """;
        var result = await redis.GetDatabase().ScriptEvaluateAsync(script, [Prefix + request.ChallengeId],
            [request.RecipientPublicKey, approver.UserId.ToString("D"), approver.SessionId.ToString("D"),
                JwkThumbprint.Encode(approver.Thumbprint), JsonSerializer.Serialize(request.DeviceTransfer),
                "auth:qr:notify:" + request.ChallengeId]);
        CheckResult((long)result);
    }

    public async Task<QrApprovedChallenge?> ConsumeAsync(string lease, QrPayload payload)
    {
        const string script = """
            local data = redis.call('HMGET', KEYS[1], 'state', 'owner', 'device_id', 'jkt', 'recipient')
            if not data[1] then return {-1} end
            if data[2] ~= ARGV[1] or data[3] ~= ARGV[2] or data[4] ~= ARGV[3] or data[5] ~= ARGV[4] then return {-2} end
            if data[1] == 'pending' then return {0} end
            if data[1] ~= 'approved' then return {-3} end
            local approved = redis.call('HMGET', KEYS[1], 'user_id', 'approver_session', 'approver_jkt', 'envelope')
            redis.call('HSET', KEYS[1], 'state', 'consumed')
            return {1, approved[1], approved[2], approved[3], approved[4]}
            """;
        var raw = await redis.GetDatabase().ScriptEvaluateAsync(script, [Prefix + payload.ChallengeId],
            [lease, payload.DeviceId.ToString("D"), payload.Jkt, payload.RecipientPublicKey]);
        var result = (RedisResult[])raw!;
        if ((long)result[0] == 0) return null;
        CheckResult((long)result[0]);
        return new(new(Guid.Parse((string)result[1]!), Guid.Parse((string)result[2]!),
            JwkThumbprint.Decode((string)result[3]!)), JsonSerializer.Deserialize<DeviceTransferEnvelope>((string)result[4]!)!);
    }

    public async Task ReleaseAsync(string lease, IPAddress? ip, QrPayload? payload)
    {
        const string script = """
            redis.call('ZREM', KEYS[1], ARGV[1])
            redis.call('ZREM', KEYS[2], ARGV[1])
            if #KEYS > 2 then
                redis.call('ZREM', KEYS[3], ARGV[1])
                if redis.call('HGET', KEYS[4], 'owner') == ARGV[1] and
                   redis.call('HGET', KEYS[4], 'state') ~= 'consumed' then redis.call('DEL', KEYS[4]) end
            end
            return 1
            """;
        RedisKey[] keys = payload is null ? [GlobalConnections, IpKey(ip)] :
            [GlobalConnections, IpKey(ip), KeyConnections(payload.Jkt), Prefix + payload.ChallengeId];
        await redis.GetDatabase().ScriptEvaluateAsync(script, keys, [lease]);
    }

    private static void CheckResult(long value)
    {
        if (value == -1) throw new BackendException("AUTH_CODE_EXPIRED");
        if (value == -2) throw new BackendException("BAD_REQUEST");
        if (value != 1) throw new BackendException("CONFLICT");
    }

    public static void ValidateApproval(QrApprovalRequest request)
    {
        var envelope = request.DeviceTransfer;
        if (request.ChallengeId is not { Length: 43 } ||
            !request.ChallengeId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
            !ValidPublicKey(request.RecipientPublicKey) || envelope is null || envelope.CryptoVersion != CryptoVersion ||
            !ValidBase64(envelope.EncryptedMasterKey, 32) || !ValidBase64(envelope.Nonce, 12) ||
            !ValidBase64(envelope.Tag, 16) || !ValidPublicKey(envelope.SenderPublicKey))
            throw new BackendException("BAD_REQUEST");
    }

    private static bool ValidBase64(string? value, int length)
    {
        if (value is null || value.Length != ((length + 2) / 3) * 4) return false;
        Span<byte> bytes = stackalloc byte[length];
        return Convert.TryFromBase64String(value, bytes, out var written) && written == length && Convert.ToBase64String(bytes) == value;
    }

    public static bool ValidPublicKey(string? value)
    {
        if (!ValidBase64(value, 32)) return false;
        var bytes = Convert.FromBase64String(value!);
        var u = new BigInteger(bytes, isUnsigned: true, isBigEndian: false);
        var p = (BigInteger.One << 255) - 19;
        // Canonical u-coordinate and no low-order X25519 points (including non-contributory keys).
        return u > 1 && u < p - 1 &&
            Convert.ToHexString(bytes) is not ("E0EB7A7C3B41B8AE1656E3FAF19FC46ADA098DEB9C32B1FD866205165F49B800" or
                "5F9C95BCA3508C24B1D0B1559C83EF5B04445CC4581C8E86D8224EDDD09F1157");
    }
}
