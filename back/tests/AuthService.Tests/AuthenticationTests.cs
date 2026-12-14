using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AuthService.Models.Auth;
using AuthService.Repositories;
using AuthService.Security;
using AuthService.Services;
using AuthService.Tokens;
using AuthService.Verification;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Shared.Web.Security.DPoP;
using StackExchange.Redis;
using Shared.Infrastructure.PostgreSQL.Sharding;
using static AuthService.Tests.YandexVerificationTests;

namespace AuthService.Tests;

public sealed class AuthenticationTests(AuthInfrastructure infrastructure) : IClassFixture<AuthInfrastructure>
{
    private const string StartUri = "https://auth.example/auth/yandex";
    private const string CallbackUri = StartUri + "/callback";

    [PostgresFact]
    public async Task YandexRegistrationKeepsVerifiedLegacyProfileMetadataWithoutOverwritingExistingUser()
    {
        var id = RandomId();
        var stub = new OAuthStub { InfoBody = $"{{\"id\":\"{id}\",\"client_id\":\"test-client\",\"display_name\":\"Legacy User\",\"default_avatar_id\":\"123/avatar\"}}" };
        using var context = new Context(infrastructure, id, stub: stub);
        using var key = new ProofKey();
        var first = await Login(context.Service, key);
        stub.InfoBody = $"{{\"id\":\"{id}\",\"client_id\":\"test-client\",\"display_name\":\"Do not replace account profile\"}}";
        Assert.Equal(first.UserId, (await Login(context.Service, key)).UserId);
        await infrastructure.Router.ExecuteInTransactionAsync("identity", first.UserId, async (connection, tx, ct) =>
        {
            await using var command = new NpgsqlCommand("SELECT name,img FROM users WHERE user_id=@user", connection, tx);
            command.Parameters.AddWithValue("user", first.UserId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            Assert.True(await reader.ReadAsync(ct));
            Assert.Equal("Legacy User", reader.GetString(0));
            Assert.Equal("https://avatars.yandex.net/get-yapic/123/avatar/islands-200", reader.GetString(1));
            return true;
        });
    }

    [PostgresFact]
    public async Task RegistrationReloginRecoveryBlockedAndShardPlacement()
    {
        using var context = new Context(infrastructure, RandomId());
        using var key = new ProofKey();
        var first = await Login(context.Service, key);
        Assert.NotEqual(Guid.Empty, first.UserId);
        Assert.Equal("DPoP", first.TokenType);
        Assert.NotEmpty(first.AccessToken);
        Assert.NotEmpty(first.RefreshToken);
        Assert.Null(first.RecoveryKey);
        using (var jwt = JsonDocument.Parse(JwkThumbprint.Decode(first.AccessToken.Split('.')[1])))
        {
            Assert.Equal(first.UserId.ToString(), jwt.RootElement.GetProperty("sub").GetString());
            Assert.Equal(JwkThumbprint.Encode(key.Thumbprint), jwt.RootElement.GetProperty("cnf").GetProperty("jkt").GetString());
            Assert.False(jwt.RootElement.TryGetProperty("is_verified", out _));
        }
        const string refreshUri = "https://auth.example/auth/refresh";
        var refreshed = await context.Service.RefreshAsync(new(first.RefreshToken), key.Sign(refreshUri), refreshUri);
        Assert.Equal(first.UserId, refreshed.UserId);
        Assert.Equal(first.SessionId, refreshed.SessionId);
        Assert.NotEmpty(refreshed.RefreshToken);
        var route = infrastructure.Router.Resolve("identity", first.UserId);
        var expected = route.ConnectionKey == "a" ? 0 : 1;
        for (var index = 0; index < 2; index++)
        {
            await using var connection = await infrastructure.Shards[index].OpenPrimaryConnectionAsync();
            await using var command = new NpgsqlCommand("SELECT count(*) FROM users WHERE user_id=@id AND phone_enc IS NULL", connection);
            command.Parameters.AddWithValue("id", first.UserId);
            Assert.Equal(index == expected ? 1L : 0L, await command.ExecuteScalarAsync());
        }
        Assert.True(await IsVerified(first));
        using var secondKey = new ProofKey();
        var second = await Login(context.Service, secondKey);
        Assert.Equal(first.UserId, second.UserId);
        Assert.NotEqual(first.SessionId, second.SessionId);

        var recovery = new RecoveryKeyEntry(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32),
            RandomNumberGenerator.GetBytes(12), RandomNumberGenerator.GetBytes(16));
        await new RecoveryKeyRepository(infrastructure.Router).CreateAsync(first.UserId, first.SessionId, recovery);
        using var thirdKey = new ProofKey();
        var third = await Login(context.Service, thirdKey);
        Assert.Equal(first.UserId, third.UserId);
        Assert.Equal(recovery.EncryptedMasterKey, third.RecoveryKey!.EncryptedMasterKey);
        Assert.False(await IsVerified(third));
        await infrastructure.Router.ExecuteInTransactionAsync("identity", first.UserId, async (connection, transaction, ct) =>
        {
            await using var command = new NpgsqlCommand("UPDATE users SET is_blocked=true WHERE user_id=@id", connection, transaction);
            command.Parameters.AddWithValue("id", first.UserId);
            return await command.ExecuteNonQueryAsync(ct);
        });
        await Error("AUTH_USER_BLOCKED", () => Login(context.Service, key));
    }

    [PostgresFact]
    public async Task ConcurrentDistinctChallengesResolveOneAccount()
    {
        // Several first registrations exercise both unique indexes, not just repeated login to one active user.
        for (var registration = 0; registration < 5; registration++)
        {
            using var context = new Context(infrastructure, RandomId());
            var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
            {
                using var key = new ProofKey();
                return await Login(context.Service, key);
            }));
            Assert.Single(results.Select(r => r.UserId).Distinct());
            Assert.Equal(8, results.Select(r => r.SessionId).Distinct().Count());
        }
    }

    [PostgresFact]
    public async Task ValidatedDpopIsRequiredAndOriginalKeyMustCompleteFlow()
    {
        using var context = new Context(infrastructure, RandomId());
        using var key = new ProofKey();
        using var wrong = new ProofKey();
        var device = Guid.NewGuid();
        await Error("AUTH_INVALID_DPOP_PROOF", () => context.Service.YandexAsync(new(device, Redirect, "en"), null, StartUri));
        var proof = key.Sign(StartUri);
        var state = State(await context.Service.YandexAsync(new(device, Redirect, "en"), proof, StartUri));
        await Error("AUTH_INVALID_DPOP_PROOF", () => context.Service.YandexAsync(new(device, Redirect, "en"), proof, StartUri));
        var request = new YandexCallbackRequest(device, state, "code");
        await Error("BAD_REQUEST", () => context.Service.YandexCallbackAsync(request, wrong.Sign(CallbackUri), CallbackUri, null));
        await context.Service.YandexCallbackAsync(request, key.Sign(CallbackUri), CallbackUri, null);
        await Error("AUTH_CODE_EXPIRED", () => context.Service.YandexCallbackAsync(request, key.Sign(CallbackUri), CallbackUri, null));
    }

    [PostgresFact]
    public async Task TelegramStillWorksWithoutAnyYandexCredentials()
    {
        using var context = new Context(infrastructure, RandomId(), yandexEnabled: false);
        using var key = new ProofKey();
        var device = Guid.NewGuid();
        var redisKey = $"auth:tg:device:{device:D}:{JwkThumbprint.Encode(key.Thumbprint)}";
        var hash = Convert.ToHexString(HMACSHA256.HashData(Convert.FromBase64String(context.Config["AUTH_TELEGRAM_HMAC_KEY"]!),
            Encoding.UTF8.GetBytes(redisKey + ":123456")));
        var db = infrastructure.Redis.GetDatabase();
        await db.HashSetAsync(redisKey, [new("telegram_id", RandomId()), new("code_hash", hash), new("attempts", 0)]);
        await db.KeyExpireAsync(redisKey, TimeSpan.FromSeconds(300));
        const string uri = "https://auth.example/auth/telegram";
        var response = await context.Service.TelegramAsync(new(device, "123456", "en"), key.Sign(uri), uri, null);
        Assert.NotNull(response);
        Assert.NotEqual(Guid.Empty, response.UserId);
        Assert.Null(response.RecoveryKey);
        await Error("AUTH_CODE_EXPIRED", () => context.Service.TelegramAsync(new(device, "123456", "en"), key.Sign(uri), uri, null));
    }

    [RedisFact]
    public async Task UnavailableRedisFailsClosedWithoutProviderCalls()
    {
        var options = new ConfigurationOptions { AbortOnConnectFail = false, ConnectTimeout = 100, AsyncTimeout = 100, ConnectRetry = 0 };
        options.EndPoints.Add(new System.Net.Sockets.UnixDomainSocketEndPoint("/tmp/opencode/nonexistent-lifeops-test.sock"));
        using var redis = await ConnectionMultiplexer.ConnectAsync(options);
        var stub = new OAuthStub();
        using var context = new Context(infrastructure, RandomId(), database: redis.GetDatabase(), stub: stub);
        using var key = new ProofKey();
        await Error("SERVICE_UNAVAILABLE", () => context.Service.YandexAsync(new(Guid.NewGuid(), Redirect, "en"), key.Sign(StartUri), StartUri));
        await Error("SERVICE_UNAVAILABLE", () => context.Service.YandexCallbackAsync(new(Guid.NewGuid(), new string('a', 43), "code"), key.Sign(CallbackUri), CallbackUri, null));
        Assert.Equal(0, stub.Calls);
    }

    private static string RandomId() => RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private Task<bool> IsVerified(VerifyResponse response) => infrastructure.Router.ExecuteInTransactionAsync(
        "identity", response.UserId, async (connection, transaction, ct) =>
        {
            await using var command = new NpgsqlCommand("SELECT is_verified FROM user_sessions WHERE user_id=@user AND id=@session", connection, transaction);
            command.Parameters.AddWithValue("user", response.UserId);
            command.Parameters.AddWithValue("session", response.SessionId);
            return (bool)(await command.ExecuteScalarAsync(ct))!;
        });

    private static async Task<VerifyResponse> Login(AuthenticationService service, ProofKey key)
    {
        var device = Guid.NewGuid();
        var state = State(await service.YandexAsync(new(device, Redirect, "en"), key.Sign(StartUri), StartUri));
        return await service.YandexCallbackAsync(new(device, state, "test-code"), key.Sign(CallbackUri), CallbackUri, null)
            ?? throw new InvalidOperationException("Login must return tokens.");
    }

    internal sealed class Context : IDisposable
    {
        private readonly JwtSigningKey _signing;
        public IConfiguration Config { get; }
        public AuthenticationService Service { get; }
        public Context(AuthInfrastructure infra, string id, bool yandexEnabled = true, IDatabase? database = null, OAuthStub? stub = null,
            IShardRouter? router = null, bool sms = false)
        {
            Config = new ConfigurationBuilder().AddConfiguration(Configuration(yandexEnabled)).AddInMemoryCollection(
                new[] { "AUTH_PHONE_HMAC_KEY", "AUTH_PHONE_ENCRYPTION_KEY", "AUTH_TELEGRAM_HMAC_KEY", "AUTH_JWT_PRIVATE_SEED", "AUTH_VERIFICATION_HMAC_KEY" }
                    .ToDictionary(k => k, _ => (string?)Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))).Build();
            var phone = new PhoneSecurity(Config);
            router ??= infra.Router;
            var db = database ?? infra.Redis.GetDatabase();
            var environment = new TestEnvironment { EnvironmentName = sms ? "Development" : "Production" };
            if (sms) Config["AUTH_VERIFICATION_MODE"] = "fixed";
            _signing = new JwtSigningKey(Config);
            Config["AUTH_JWT_PUBLIC_KEY"] = Convert.ToBase64String(_signing.ExportPublicKey());
            Service = new AuthenticationService(new UserDirectoryRepository(infra.Directory, phone),
                new UserRepository(router, phone), new SessionRepository(router, Config),
                new RecoveryKeyRepository(router), sms ? new VerificationCodeService(db, Config, environment,
                    new VerificationRateLimiter(db, Config, environment)) : null!, new TelegramVerificationService(db, Config),
                new YandexVerificationService(db, stub ?? new OAuthStub { InfoBody = $"{{\"id\":\"{id}\",\"client_id\":\"test-client\"}}" }, Config),
                new DpopProofValidator(new DpopReplayProtection(db)), new AccessTokenService(_signing, Config), Config, environment);
        }
        public void Dispose() => _signing.Dispose();
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "AuthService.Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    internal sealed class ProofKey : IDisposable
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public byte[] Thumbprint { get { var q = _key.ExportParameters(false).Q; return JwkThumbprint.Compute(q.X!, q.Y!); } }
        public string Sign(string uri, string method = "POST", string? accessToken = null)
        {
            var q = _key.ExportParameters(false).Q;
            var header = new { typ = "dpop+jwt", alg = "ES256", jwk = new { kty = "EC", crv = "P-256", x = JwkThumbprint.Encode(q.X!), y = JwkThumbprint.Encode(q.Y!) } };
            var payload = new Dictionary<string, object>
            {
                ["jti"] = Guid.NewGuid().ToString("N"), ["htm"] = method, ["htu"] = uri,
                ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
            if (accessToken is not null) payload["ath"] = JwkThumbprint.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(accessToken)));
            var input = JwkThumbprint.Encode(JsonSerializer.SerializeToUtf8Bytes(header)) + "." + JwkThumbprint.Encode(JsonSerializer.SerializeToUtf8Bytes(payload));
            return input + "." + JwkThumbprint.Encode(_key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }
        public void Dispose() => _key.Dispose();
    }
}
