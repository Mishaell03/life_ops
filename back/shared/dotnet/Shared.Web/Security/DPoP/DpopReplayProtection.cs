using System.Security.Cryptography;
using System.Text;
using StackExchange.Redis;

namespace Shared.Web.Security.DPoP;

public sealed class DpopReplayProtection
{
    private readonly IDatabase _redis;

    public DpopReplayProtection(IDatabase redis)
    {
        _redis = redis;
    }

    public async Task<bool> TryUseAsync(
        byte[] thumbprint,
        string jti)
    {
        var jtiHash = SHA256.HashData(Encoding.UTF8.GetBytes(jti));

        var key = $"auth:dpop:replay:v1:" + $"{JwkThumbprint.Encode(thumbprint)}:" + $"{JwkThumbprint.Encode(jtiHash)}";

        return await _redis.StringSetAsync(
            key,
            "1",
            expiry: TimeSpan.FromSeconds(120),
            when: When.NotExists);
    }
}