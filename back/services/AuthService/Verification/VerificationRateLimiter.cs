using System.Security.Cryptography;
using System.Text;
using AuthService.Security;
using Shared.Infrastructure.Errors;
using StackExchange.Redis;

namespace AuthService.Verification;

public sealed class VerificationRateLimiter
{
    private readonly IDatabase _redis;
    private readonly byte[] _hmacKey;
    private readonly string _prefix;

    private readonly int _window;
    private readonly int _resend;

    private readonly int _phoneLimit;
    private readonly int _deviceLimit;

    public VerificationRateLimiter(
        IDatabase redis,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        _redis = redis;
        _prefix = environment.IsDevelopment() ? "auth:dev:rate:" : "auth:rate:";
        _window = configuration.GetValue("AUTH_RATE_LIMIT_WINDOW_SECONDS", 3600);
        _resend = configuration.GetValue("AUTH_VERIFICATION_RESEND_SECONDS", 60);
        _phoneLimit = configuration.GetValue("AUTH_RATE_LIMIT_PHONE", 5);
        _deviceLimit = configuration.GetValue("AUTH_RATE_LIMIT_DEVICE", 10);
        var key = configuration["AUTH_VERIFICATION_HMAC_KEY"]
                  ?? throw new InvalidOperationException("AUTH_VERIFICATION_HMAC_KEY is required.");

        _hmacKey = Convert.FromBase64String(key);

        if (_hmacKey.Length != 32 ||
            _window <= 0 ||
            _resend <= 0 ||
            _phoneLimit <= 0 ||
            _deviceLimit <= 0)
        {
            throw new InvalidOperationException("Invalid rate limiter configuration.");
        }
    }

    public async Task EnsureAllowedAsync(
        string phone,
        string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 255)
        {
            throw new BackendException("BAD_REQUEST");
        }

        var normalizedPhone = PhoneNormalizer.Normalize(phone);
        var phoneHash = Hash("phone", normalizedPhone);
        var deviceHash = Hash("device", deviceId);

        const string script = """
                              -- Check resend cooldown
                              if redis.call('EXISTS', KEYS[1]) == 1 then
                                  return 0
                              end

                              -- Check limits
                              for i = 2, 3 do
                                  local count = tonumber(
                                      redis.call('GET', KEYS[i]) or '0'
                                  )

                                  local limit = tonumber(ARGV[i + 1])

                                  if count >= limit then
                                      return 0
                                  end
                              end

                              -- Reserve resend cooldown
                              redis.call(
                                  'SET', KEYS[1], '1',
                                  'EX', ARGV[1]
                              )

                              -- Increment counters
                              for i = 2, 3 do
                                  local count = redis.call('INCR', KEYS[i])

                                  if count == 1 then
                                      redis.call('EXPIRE', KEYS[i], ARGV[2])
                                  end
                              end

                              return 1
                              """;

        var result = await _redis.ScriptEvaluateAsync(
            script,
            keys:
            [
                $"{_prefix}cooldown:{phoneHash}",
                $"{_prefix}phone:{phoneHash}",
                $"{_prefix}device:{deviceHash}"
            ],
            values:
            [
                _resend,
                _window,
                _phoneLimit,
                _deviceLimit
            ]);

        if ((long)result != 1)
        {
            throw new BackendException("TOO_MANY_REQUESTS");
        }
    }

    private string Hash(string type, string value)
    {
        var payload = Encoding.UTF8.GetBytes($"lifeops:rate:v1:{type}:{value}");

        return Convert.ToHexString(HMACSHA256.HashData(_hmacKey, payload));
    }
}