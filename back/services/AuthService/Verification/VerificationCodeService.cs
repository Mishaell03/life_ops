using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AuthService.Security;
using StackExchange.Redis;
using Shared.Infrastructure.Errors;

namespace AuthService.Verification;

public sealed class VerificationCodeService
{
    private readonly IDatabase _redis;
    private readonly byte[] _hmacKey;

    private readonly string _mode;
    private readonly string _keyPrefix;

    private readonly int _ttl;
    private readonly int _maxAttempts;

    private readonly VerificationRateLimiter _rateLimiter;

    public VerificationCodeService(
        IDatabase redis,
        IConfiguration configuration,
        IHostEnvironment environment,
        VerificationRateLimiter rateLimiter)
    {
        _redis = redis;
        _rateLimiter = rateLimiter;

        _mode = configuration["AUTH_VERIFICATION_MODE"] ?? "production";
        _ttl = configuration.GetValue("AUTH_VERIFICATION_TTL_SECONDS", 300);
        _maxAttempts = configuration.GetValue("AUTH_VERIFICATION_MAX_ATTEMPTS", 5);

        var key = configuration["AUTH_VERIFICATION_HMAC_KEY"] ??
                  throw new InvalidOperationException("AUTH_VERIFICATION_HMAC_KEY is required.");

        _hmacKey = Convert.FromBase64String(key);

        if (_hmacKey.Length != 32)
        {
            throw new InvalidOperationException("Verification HMAC key must contain 32 bytes.");
        }

        if (_mode is not ("fixed" or "console" or "production"))
        {
            throw new InvalidOperationException("Invalid verification mode.");
        }

        if (_mode != "production" && !environment.IsDevelopment())
        {
            throw new InvalidOperationException("Test verification modes require Development.");
        }

        if (_ttl is < 1 or > 600 || _maxAttempts is < 1 or > 10)
        {
            throw new InvalidOperationException("Invalid verification configuration.");
        }

        _keyPrefix = environment.IsDevelopment() ? $"auth:dev:verification:{_mode}:" : $"auth:verification:{_mode}:";
    }

    // Create a challenge bound to the device authentication key
    public async Task<VerificationChallenge> CreateAsync(
        string phone,
        string deviceId,
        VerificationChannel channel,
        
        byte[] verifiedThumbprint, CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNormalizer.Normalize(phone);

        ValidateContext(deviceId, channel, verifiedThumbprint);

        cancellationToken.ThrowIfCancellationRequested();
        await _rateLimiter.EnsureAllowedAsync(normalized, deviceId).WaitAsync(cancellationToken);

        var challengeId = Guid.NewGuid();
        var code = GenerateCode();

        var contextHash = HashContext(
            challengeId,
            normalized,
            deviceId,
            channel,
            verifiedThumbprint);

        var codeHash = HashCode(contextHash, code);

        const string script = """
                              if redis.call('EXISTS', KEYS[1]) == 1 then
                                  return 0
                              end

                              redis.call(
                                  'HSET', KEYS[1],
                                  'context_hash', ARGV[1],
                                  'code_hash', ARGV[2],
                                  'attempts', 0,
                                  'max_attempts', ARGV[3]
                              )

                              redis.call('EXPIRE', KEYS[1], ARGV[4])

                              return 1
                              """;

        cancellationToken.ThrowIfCancellationRequested();
        var result = await _redis.ScriptEvaluateAsync(
            script,
            keys: [GetKey(challengeId)],
            values: [contextHash, codeHash, _maxAttempts, _ttl]).WaitAsync(cancellationToken);

        if ((long)result != 1)
        {
            throw new InvalidOperationException("Unable to create verification challenge.");
        }

        return new VerificationChallenge(challengeId, code, _ttl);
    }

    // Verify and consume the challenge
    public async Task<VerificationResult> VerifyAsync(
        Guid challengeId,
        string phone,
        string deviceId,
        VerificationChannel channel,
        
        byte[] verifiedThumbprint,
        string code, CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNormalizer.Normalize(phone);

        ValidateContext(deviceId, channel, verifiedThumbprint);

        var expectedLength = _mode == "production" ? 6 : 4;

        if (string.IsNullOrEmpty(code) ||
            code.Length != expectedLength ||
            !code.All(char.IsAsciiDigit))
        {
            return VerificationResult.InvalidCode;
        }

        var contextHash = HashContext(
            challengeId,
            normalized,
            deviceId,
            channel,
            verifiedThumbprint);

        var codeHash = HashCode(contextHash, code);

        const string script = """
                              local storedContext = redis.call(
                                  'HGET', KEYS[1], 'context_hash'
                              )

                              if not storedContext then
                                  return 2
                              end

                              if storedContext ~= ARGV[1] then
                                  return 1
                              end

                              local storedHash = redis.call(
                                  'HGET', KEYS[1], 'code_hash'
                              )

                              local attempts = tonumber(redis.call(
                                  'HGET', KEYS[1], 'attempts'
                              ))

                              local maxAttempts = tonumber(redis.call(
                                  'HGET', KEYS[1], 'max_attempts'
                              ))

                              if attempts >= maxAttempts then
                                  return 3
                              end

                              if storedHash == ARGV[2] then
                                  redis.call('DEL', KEYS[1])
                                  return 0
                              end

                              attempts = redis.call(
                                  'HINCRBY', KEYS[1], 'attempts', 1
                              )

                              if attempts >= maxAttempts then
                                  return 3
                              end

                              return 1
                              """;

        cancellationToken.ThrowIfCancellationRequested();
        var result = await _redis.ScriptEvaluateAsync(
            script,
            keys: [GetKey(challengeId)],
            values: [contextHash, codeHash]).WaitAsync(cancellationToken);

        return (long)result switch
        {
            0 => VerificationResult.Success,
            1 => VerificationResult.InvalidCode,
            2 => VerificationResult.Expired,
            3 => VerificationResult.AttemptsExceeded,

            _ => throw new InvalidOperationException("Unexpected verification result.")
        };
    }

    private string GenerateCode()
    {
        return _mode switch
        {
            "fixed" => "0000",
            "console" => RandomNumberGenerator.GetInt32(0, 10000)
                .ToString("D4", CultureInfo.InvariantCulture),
            "production" => RandomNumberGenerator.GetInt32(0, 1000000)
                .ToString("D6", CultureInfo.InvariantCulture),

            _ => throw new InvalidOperationException("Invalid verification mode.")
        };
    }

    // Bind the challenge to its original verification context
    private string HashContext(
        Guid challengeId,
        string phone,
        string deviceId,
        VerificationChannel channel,
        
        byte[] thumbprint)
    {
        var payload = JsonSerializer.Serialize(new[]
        {
            "lifeops:verification:context:v1",
            _keyPrefix,
            challengeId.ToString("N"),
            phone,
            deviceId,
            channel.ToString(),
            Convert.ToHexString(thumbprint)
        });

        return ComputeHmac(payload);
    }

    private string HashCode(string contextHash, string code)
    {
        var payload = JsonSerializer.Serialize(new[]
        {
            "lifeops:verification:code:v1",
            contextHash,
            code
        });

        return ComputeHmac(payload);
    }

    private string ComputeHmac(string payload)
    {
        return Convert.ToHexString(
            HMACSHA256.HashData(
                _hmacKey, Encoding.UTF8.GetBytes(payload)
            )
        );
    }

    private RedisKey GetKey(Guid challengeId)
    {
        return $"{_keyPrefix}{challengeId:N}";
    }

    private static void ValidateContext(
        string deviceId,
        VerificationChannel channel,
        byte[] thumbprint)
    {
        if (string.IsNullOrWhiteSpace(deviceId) ||
            deviceId.Length > 255 ||
            !Enum.IsDefined(channel) ||
            thumbprint is null ||
            thumbprint.Length != 32)
        {
            throw new BackendException("BAD_REQUEST");
        }
    }
}
