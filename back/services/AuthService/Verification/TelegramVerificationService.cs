using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Shared.Infrastructure.Errors;
using Shared.Web.Security.DPoP;
using StackExchange.Redis;

namespace AuthService.Verification;

public sealed class TelegramVerificationService
{
    private const string KeyPrefix = "auth:tg:device:";

    private readonly IDatabase _redis;
    private readonly byte[] _hmacKey;

    public TelegramVerificationService(
        IDatabase redis,
        IConfiguration configuration)
    {
        _redis = redis;

        var key = configuration["AUTH_TELEGRAM_HMAC_KEY"] ??
                  throw new InvalidOperationException("AUTH_TELEGRAM_HMAC_KEY is required.");

        _hmacKey = Convert.FromBase64String(key);

        if (_hmacKey.Length != 32)
        {
            throw new InvalidOperationException("Telegram HMAC key must contain 32 bytes.");
        }
    }

    // Verify and consume Telegram authorization code
    public async Task<long> VerifyAsync(
        Guid deviceId,
        string code,
        byte[] thumbprint)
    {
        if (deviceId == Guid.Empty ||
            code is null ||
            code.Length != 6 ||
            !code.All(char.IsAsciiDigit) ||
            thumbprint.Length != 32)
        {
            throw new BackendException("BAD_REQUEST");
        }

        var key = $"{KeyPrefix}{deviceId:D}:" + JwkThumbprint.Encode(thumbprint);

        var hash = HashCode(key, code);

        const string script = """
                              local stored_hash = redis.call(
                                  'HGET', KEYS[1], 'code_hash'
                              )

                              if not stored_hash then
                                  return '-1'
                              end

                              local attempts = tonumber(
                                  redis.call('HGET', KEYS[1], 'attempts') or '0'
                              )

                              if attempts >= 5 then
                                  redis.call('DEL', KEYS[1])
                                  return '-3'
                              end

                              if stored_hash ~= ARGV[1] then
                                  attempts = redis.call(
                                      'HINCRBY', KEYS[1], 'attempts', 1
                                  )

                                  if attempts >= 5 then
                                      redis.call('DEL', KEYS[1])
                                      return '-3'
                                  end

                                  return '-2'
                              end

                              local telegram_id = redis.call(
                                  'HGET', KEYS[1], 'telegram_id'
                              )

                              redis.call('DEL', KEYS[1])

                              return telegram_id
                              """;

        var result = await _redis.ScriptEvaluateAsync(
            script,
            keys: [key],
            values: [hash]);

        var value = (string?)result;

        switch (value)
        {
            case "-1":
                throw new BackendException("AUTH_CODE_EXPIRED");
            case "-2":
                throw new BackendException("AUTH_INVALID_CODE");
            case "-3":
                throw new BackendException("AUTH_ATTEMPTS_EXCEEDED");
        }

        if (!long.TryParse(
                value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var telegramId) || telegramId <= 0)
        {
            throw new InvalidOperationException("Invalid Telegram challenge data.");
        }

        return telegramId;
    }

    private string HashCode(string key, string code)
    {
        var payload = Encoding.UTF8.GetBytes($"{key}:{code}");

        return Convert.ToHexString(HMACSHA256.HashData(_hmacKey, payload));
    }
}
