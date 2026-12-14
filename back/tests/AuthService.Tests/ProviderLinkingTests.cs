using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AuthService.Models.Auth;
using AuthService.Repositories;
using AuthService.Verification;
using Shared.Infrastructure.PostgreSQL.Sharding;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;
using Microsoft.AspNetCore.TestHost;
using Npgsql;
using StackExchange.Redis;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.YandexVerificationTests;

namespace AuthService.Tests;

public sealed class ProviderLinkingTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    private const string Telegram = "https://localhost/auth/telegram";
    private const string Yandex = "https://localhost/auth/yandex";
    private const string Callback = Yandex + "/callback";
    private static string NewIdentity() => RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString();
    private static Context NewContext(AuthInfrastructure infra, OAuthStub? stub = null) => new(infra, NewIdentity(), stub: stub);

    private static async Task<HttpResponseMessage> Post(HttpClient client, string uri, object body, ProofKey key,
        VerifyResponse? session = null, string? proof = null, string? authorization = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("DPoP", proof ?? key.Sign(uri, accessToken: session?.AccessToken));
        if (authorization is not null || session is not null)
            request.Headers.TryAddWithoutValidation("Authorization", authorization ?? "DPoP " + session!.AccessToken);
        return await client.SendAsync(request);
    }

    private static async Task<VerifyResponse> ReadLogin(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var r = json.RootElement;
        return new(new(r.GetProperty("access_token").GetString()!, r.GetProperty("refresh_token").GetString()!,
            r.GetProperty("token_type").GetString()!, r.GetProperty("user_id").GetGuid(), r.GetProperty("session_id").GetGuid(),
            r.GetProperty("session_expires_at").GetDateTime()), null);
    }

    private async Task<TelegramVerificationRequest> TelegramCode(Context context, ProofKey key, string identity, string intent = "login")
    {
        var device = Guid.NewGuid();
        var name = $"auth:tg:device:{device:D}:{Shared.Web.Security.DPoP.JwkThumbprint.Encode(key.Thumbprint)}";
        var hash = Convert.ToHexString(HMACSHA256.HashData(Convert.FromBase64String(context.Config["AUTH_TELEGRAM_HMAC_KEY"]!),
            Encoding.UTF8.GetBytes(name + ":123456")));
        var db = infra.Redis.GetDatabase();
        await db.HashSetAsync(name, [new("telegram_id", identity), new("code_hash", hash), new("attempts", 0)]);
        await db.KeyExpireAsync(name, TimeSpan.FromSeconds(300));
        return new(device, "123456", "en", intent);
    }

    private async Task<VerifyResponse> TelegramLogin(HttpClient client, Context context, ProofKey key, string identity)
    {
        using var response = await Post(client, Telegram, await TelegramCode(context, key, identity), key);
        return await ReadLogin(response);
    }

    private static async Task<(Guid Device, string State)> InitializeYandex(HttpClient client, ProofKey key,
        VerifyResponse? session = null, string intent = "login")
    {
        var device = Guid.NewGuid();
        using var response = await Post(client, Yandex, new YandexAuthorizationRequest(device, Redirect, "en", intent), key, session);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var authorization = (await response.Content.ReadFromJsonAsync<YandexAuthorizationResponse>())!;
        return (device, State(authorization));
    }

    private static async Task<VerifyResponse> YandexLogin(HttpClient client, ProofKey key)
    {
        var (device, state) = await InitializeYandex(client, key);
        using var response = await Post(client, Callback, new YandexCallbackRequest(device, state, "code"), key);
        return await ReadLogin(response);
    }

    private static async Task LinkYandex(HttpClient client, VerifyResponse session, ProofKey key)
    {
        var (device, state) = await InitializeYandex(client, key, session, "link");
        // Missing callback intent is derived from Redis; resource authentication is still mandatory.
        using var response = await Post(client, Callback, new YandexCallbackRequest(device, state, "code"), key, session);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task TelegramLinkIsIdempotentAndBothProvidersLoginToSameUserWithoutLinkSideEffects()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var original = await YandexLogin(client, key);
        var recovery = new RecoveryKeyEntry(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32),
            RandomNumberGenerator.GetBytes(12), RandomNumberGenerator.GetBytes(16));
        await new RecoveryKeyRepository(infra.Router).CreateAsync(original.UserId, original.SessionId, recovery);
        var before = await Snapshot(original.UserId);
        var identity = NewIdentity();
        for (var n = 0; n < 2; n++)
        {
            using var response = await Post(client, Telegram, await TelegramCode(context, key, identity, "link"), key, original);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsStringAsync());
        }
        Assert.Equal(before, await Snapshot(original.UserId));
        Assert.Equal(original.UserId, await Owner("tg", identity));
        Assert.Equal(recovery.EncryptedMasterKey, (await new RecoveryKeyRepository(infra.Router).FindAsync(original.UserId))!.EncryptedMasterKey);
        using var newKey = new ProofKey();
        Assert.Equal(original.UserId, (await TelegramLogin(client, context, newKey, identity)).UserId);
        Assert.Equal(original.UserId, (await YandexLogin(client, newKey)).UserId);
    }

    [PostgresFact]
    public async Task YandexLinkIsBoundToCurrentUserAndDoesNotRegisterOrCreateSessions()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var telegramId = NewIdentity();
        var original = await TelegramLogin(client, context, key, telegramId);
        var before = await Snapshot(original.UserId);
        await LinkYandex(client, original, key);
        await LinkYandex(client, original, key);
        Assert.Equal(before, await Snapshot(original.UserId));
        Assert.Equal(original.UserId, (await YandexLogin(client, key)).UserId);
        Assert.Equal(original.UserId, (await TelegramLogin(client, context, key, telegramId)).UserId);
    }

    [PostgresFact]
    public async Task RequestsOmittingIntentRetainAnonymousLoginAndNeverImplicitlyLink()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var code = await TelegramCode(context, key, NewIdentity());
        using var telegram = await Post(client, Telegram, new { device_id = code.DeviceId, code = code.Code, language = "en" }, key);
        var first = await ReadLogin(telegram);
        var device = Guid.NewGuid();
        using var initialization = await Post(client, Yandex, new { device_id = device, redirect_uri = Redirect, language = "en" }, key);
        Assert.Equal(HttpStatusCode.OK, initialization.StatusCode);
        var authorization = (await initialization.Content.ReadFromJsonAsync<YandexAuthorizationResponse>())!;
        using var callback = await Post(client, Callback, new { device_id = device, state = State(authorization), code = "code" }, key);
        var second = await ReadLogin(callback);
        Assert.NotEqual(first.UserId, second.UserId); // Unrelated verified identities are not merged, even with the same device key.
    }

    [PostgresFact]
    public async Task TelegramOwnershipAndPerUserProviderSlotConflictsNeverTransferMappings()
    {
        using var context = NewContext(infra);
        using var a = new ProofKey();
        using var b = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var target = await YandexLogin(client, a);
        var ownedId = NewIdentity();
        var other = await TelegramLogin(client, context, b, ownedId);
        using var owned = await Post(client, Telegram, await TelegramCode(context, a, ownedId, "link"), a, target);
        Assert.Equal(HttpStatusCode.Conflict, owned.StatusCode);
        Assert.Equal(other.UserId, await Owner("tg", ownedId));
        var linkedId = NewIdentity();
        using var linked = await Post(client, Telegram, await TelegramCode(context, a, linkedId, "link"), a, target);
        Assert.Equal(HttpStatusCode.NoContent, linked.StatusCode);
        var replacement = NewIdentity();
        using var conflict = await Post(client, Telegram, await TelegramCode(context, a, replacement, "link"), a, target);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Null(await Owner("tg", replacement));
        Assert.Equal(target.UserId, await Owner("tg", linkedId));
    }

    [PostgresFact]
    public async Task ConcurrentYandexLinkingByDifferentUsersHasOneWinner()
    {
        using var context = NewContext(infra);
        using var a = new ProofKey();
        using var b = new ProofKey();
        await using var instanceA = await QrPipeline.StartAsync(infra, context);
        await using var secondRedis = await infra.ConnectRedisAsync();
        await using var instanceB = await QrPipeline.StartAsync(infra, context, secondRedis);
        using var first = instanceA.GetTestClient();
        using var second = instanceB.GetTestClient();
        var userA = await TelegramLogin(first, context, a, NewIdentity());
        var userB = await TelegramLogin(second, context, b, NewIdentity());
        var flowA = await InitializeYandex(first, a, userA, "link");
        var flowB = await InitializeYandex(second, b, userB, "link");
        var responses = await Task.WhenAll(
            Post(first, Callback, new YandexCallbackRequest(flowA.Device, flowA.State, "code", "link"), a, userA),
            Post(second, Callback, new YandexCallbackRequest(flowB.Device, flowB.State, "code", "link"), b, userB));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var expected = responses[0].StatusCode == HttpStatusCode.NoContent ? userA.UserId : userB.UserId;
        foreach (var response in responses) response.Dispose();
        using var third = new ProofKey();
        Assert.Equal(expected, (await YandexLogin(first, third)).UserId);
    }

    [PostgresFact]
    public async Task ConcurrentDifferentTelegramIdentitiesCannotReplaceSameUserProviderSlot()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var target = await YandexLogin(client, key);
        var identities = new[] { NewIdentity(), NewIdentity() };
        var requests = new[] { await TelegramCode(context, key, identities[0], "link"), await TelegramCode(context, key, identities[1], "link") };
        var proofs = requests.Select(_ => key.Sign(Telegram, accessToken: target.AccessToken)).ToArray();
        var responses = await Task.WhenAll(requests.Select((request, n) => Post(client, Telegram, request, key, target, proofs[n])));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(1, (await Task.WhenAll(identities.Select(i => Owner("tg", i)))).Count(u => u == target.UserId));
        foreach (var response in responses) response.Dispose();
    }

    [PostgresFact]
    public async Task ExplicitLinkRequiresSuccessfulResourceAuthenticationAndNeverFallsBackToLogin()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        using var wrong = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var target = await YandexLogin(client, key);
        var identity = NewIdentity();
        var request = await TelegramCode(context, key, identity, "link");
        using var missing = await Post(client, Telegram, request, key);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        using var invalid = await Post(client, Telegram, request, key, target, authorization: "DPoP invalid-token");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        using var badProof = await Post(client, Telegram, request, key, target, proof: key.Sign(Telegram));
        Assert.Equal(HttpStatusCode.Unauthorized, badProof.StatusCode);
        using var wrongKey = await Post(client, Telegram, request, wrong, target);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKey.StatusCode);
        using var missingYandex = await Post(client, Yandex, new YandexAuthorizationRequest(Guid.NewGuid(), Redirect, "en", "link"), key);
        Assert.Equal(HttpStatusCode.Unauthorized, missingYandex.StatusCode);
        using var invalidYandex = await Post(client, Yandex, new YandexAuthorizationRequest(Guid.NewGuid(), Redirect, "en", "link"), key,
            target, proof: key.Sign(Yandex));
        Assert.Equal(HttpStatusCode.Unauthorized, invalidYandex.StatusCode);
        using var codeForWrongKey = await Post(client, Telegram, await TelegramCode(context, wrong, identity, "link"), key, target);
        Assert.Equal(HttpStatusCode.BadRequest, codeForWrongKey.StatusCode);
        Assert.Null(await Owner("tg", identity));
        var proof = key.Sign(Telegram, accessToken: target.AccessToken);
        using var valid = await Post(client, Telegram, request, key, target, proof);
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode); // Would fail if the resource proof was consumed twice.
        var nextRequest = await TelegramCode(context, key, identity, "link");
        using var replayed = await Post(client, Telegram, nextRequest, key, target, proof);
        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);

        using var bodyIdentity = await Post(client, Telegram, new
        {
            device_id = nextRequest.DeviceId, code = "123456", language = "en", intent = "link",
            user_id = Guid.NewGuid(), session_id = Guid.NewGuid(), provider_user_id = NewIdentity()
        }, key, target);
        Assert.Equal(HttpStatusCode.NoContent, bodyIdentity.StatusCode); // Replayed request code was not consumed by rejected authentication.
        Assert.Equal(target.UserId, await Owner("tg", identity));
    }

    [PostgresFact]
    public async Task RevokedExpiredUnverifiedAndBlockedSessionsCannotLinkOrInitializeOAuth()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var target = await YandexLogin(client, key);
        foreach (var mutation in new[] { "revoked_at=clock_timestamp()", "expires_at=clock_timestamp()-interval '1 second'", "is_verified=false" })
        {
            await ChangeSession(target, mutation);
            await AssertForbidden();
            await ChangeSession(target, "revoked_at=NULL, expires_at=clock_timestamp()+interval '1 day', is_verified=true");
        }
        await infra.Router.ExecuteInTransactionAsync("identity", target.UserId, async (connection, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("UPDATE users SET is_blocked=true WHERE user_id=@user", connection, tx);
            cmd.Parameters.AddWithValue("user", target.UserId);
            return await cmd.ExecuteNonQueryAsync(ct);
        });
        await AssertForbidden();

        async Task AssertForbidden()
        {
            var identity = NewIdentity();
            using var telegram = await Post(client, Telegram, await TelegramCode(context, key, identity, "link"), key, target);
            Assert.Equal(HttpStatusCode.Forbidden, telegram.StatusCode);
            Assert.Null(await Owner("tg", identity));
            using var oauth = await Post(client, Yandex, new YandexAuthorizationRequest(Guid.NewGuid(), Redirect, "en", "link"), key, target);
            Assert.Equal(HttpStatusCode.Forbidden, oauth.StatusCode);
        }
    }

    [PostgresFact]
    public async Task OAuthStoredIntentAccountAndSessionBindingsCannotBeSubstituted()
    {
        var stub = new OAuthStub();
        using var context = NewContext(infra, stub);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var telegramId = NewIdentity();
        var target = await TelegramLogin(client, context, key, telegramId);
        var other = await TelegramLogin(client, context, key, NewIdentity()); // Same DPoP key: account binding must still be checked.
        var otherSession = await TelegramLogin(client, context, key, telegramId);
        var flow = await InitializeYandex(client, key, target, "link");
        var db = infra.Redis.GetDatabase();
        Assert.Equal("link", await db.HashGetAsync("auth:ya:state:" + flow.State, "intent"));
        Assert.Equal(target.UserId.ToString("D"), await db.HashGetAsync("auth:ya:state:" + flow.State, "user_id"));
        Assert.Equal(target.SessionId.ToString("D"), await db.HashGetAsync("auth:ya:state:" + flow.State, "session_id"));
        using var substituted = await Post(client, Callback, new YandexCallbackRequest(flow.Device, flow.State, "code", "login"), key);
        Assert.Equal(HttpStatusCode.BadRequest, substituted.StatusCode);
        using var missing = await Post(client, Callback, new YandexCallbackRequest(flow.Device, flow.State, "code"), key);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        foreach (var wrong in new[] { other, otherSession })
        {
            using var response = await Post(client, Callback, new YandexCallbackRequest(flow.Device, flow.State, "code", "link"), key, wrong);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        using var wrongDevice = await Post(client, Callback, new YandexCallbackRequest(Guid.NewGuid(), flow.State, "code", "link"), key, target);
        Assert.Equal(HttpStatusCode.BadRequest, wrongDevice.StatusCode);
        using var missingExplicit = await Post(client, Callback, new YandexCallbackRequest(flow.Device, flow.State, "code", "link"), key);
        Assert.Equal(HttpStatusCode.Unauthorized, missingExplicit.StatusCode);
        Assert.Equal(0, stub.Calls);
        using var valid = await Post(client, Callback, new YandexCallbackRequest(flow.Device, flow.State, "code"), key, target);
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        using var replay = await Post(client, Callback, new YandexCallbackRequest(flow.Device, flow.State, "code", "link"), key, target);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal(2, stub.Calls);

        var login = await InitializeYandex(client, key);
        using var loginToLink = await Post(client, Callback, new YandexCallbackRequest(login.Device, login.State, "code", "link"), key, target);
        Assert.Equal(HttpStatusCode.BadRequest, loginToLink.StatusCode);
        Assert.Equal(2, stub.Calls);
        using var ordinary = await Post(client, Callback, new YandexCallbackRequest(login.Device, login.State, "code"), key);
        Assert.Equal(target.UserId, (await ReadLogin(ordinary)).UserId);
    }

    [PostgresFact]
    public async Task YandexIdentityOwnedByAnotherUserCannotBeLinked()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var owner = await YandexLogin(client, key);
        var target = await TelegramLogin(client, context, key, NewIdentity());
        var before = await Snapshot(target.UserId);
        var flow = await InitializeYandex(client, key, target, "link");
        using var conflict = await Post(client, Callback, new YandexCallbackRequest(flow.Device, flow.State, "code", "link"), key, target);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(before, await Snapshot(target.UserId));
        Assert.Equal(owner.UserId, (await YandexLogin(client, key)).UserId);
    }

    [PostgresFact]
    public async Task RevocationBeforeCallbackAndRevocationDuringOAuthBothPreventLinking()
    {
        foreach (var scenario in new[] { (DuringOAuth: false, BlockUser: false), (DuringOAuth: true, BlockUser: false), (DuringOAuth: true, BlockUser: true) })
        {
            var stub = new OAuthStub { InfoBody = $"{{\"id\":\"{NewIdentity()}\",\"client_id\":\"test-client\"}}" };
            using var context = NewContext(infra, stub);
            using var key = new ProofKey();
            await using var app = await QrPipeline.StartAsync(infra, context);
            using var client = app.GetTestClient();
            var target = await TelegramLogin(client, context, key, NewIdentity());
            var before = await Snapshot(target.UserId);
            var flow = await InitializeYandex(client, key, target, "link");
            if (scenario.DuringOAuth) stub.BeforeInfo = async () =>
            {
                if (!scenario.BlockUser) await ChangeSession(target, "revoked_at=clock_timestamp()");
                else await infra.Router.ExecuteInTransactionAsync("identity", target.UserId, async (connection, tx, ct) =>
                {
                    await using var cmd = new NpgsqlCommand("UPDATE users SET is_blocked=true WHERE user_id=@user", connection, tx);
                    cmd.Parameters.AddWithValue("user", target.UserId);
                    return await cmd.ExecuteNonQueryAsync(ct);
                });
            };
            else await ChangeSession(target, "revoked_at=clock_timestamp()");
            using var forbidden = await Post(client, Callback, new YandexCallbackRequest(flow.Device, flow.State, "code", "link"), key, target);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            Assert.Equal(scenario.DuringOAuth ? 2 : 0, stub.Calls);
            Assert.Equal(before, await Snapshot(target.UserId));
            using var identity = JsonDocument.Parse(stub.InfoBody);
            Assert.Null(await Owner("ya", identity.RootElement.GetProperty("id").GetString()!));
        }
    }

    [PostgresFact]
    public async Task QrApprovalQuotasAreDistributedAndRejectBeforeOpeningShardTransactions()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        var counter = new CountingRouter(infra.Router);
        var repository = new SessionRepository(counter, context.Config);
        await using var a = await QrPipeline.StartAsync(infra, context, sessions: repository);
        await using var otherRedis = await infra.ConnectRedisAsync();
        await using var b = await QrPipeline.StartAsync(infra, context, otherRedis, repository);
        using var clientA = a.GetTestClient();
        using var clientB = b.GetTestClient();
        var telegramId = NewIdentity();
        var sessions = new List<VerifyResponse>();
        for (var n = 0; n < 4; n++) sessions.Add(await TelegramLogin(clientA, context, key, telegramId));
        const string uri = "https://localhost/auth/qr/approve";
        QrApprovalRequest Request() => new(Shared.Web.Security.DPoP.JwkThumbprint.Encode(RandomNumberGenerator.GetBytes(32)),
            QrAuthenticationTests.PublicKey(), QrAuthenticationTests.Envelope());
        for (var n = 0; n < 30; n++)
        {
            using var response = await Post(n % 2 == 0 ? clientA : clientB, uri, Request(), key, sessions[n / 10]);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); // Trust check succeeds, unknown challenge expires.
            Assert.Equal(n + 1, counter.Transactions);
            if (n == 9)
            {
                using var sessionLimited = await Post(clientB, uri, Request(), key, sessions[0]);
                Assert.Equal(HttpStatusCode.TooManyRequests, sessionLimited.StatusCode);
                Assert.Equal(10, counter.Transactions);
            }
        }
        using var userLimited = await Post(clientB, uri, Request(), key, sessions[3]);
        Assert.Equal(HttpStatusCode.TooManyRequests, userLimited.StatusCode);
        Assert.Equal(30, counter.Transactions);
        var ttl = await infra.Redis.GetDatabase().KeyTimeToLiveAsync("auth:qr:approve:user:" + sessions[0].UserId.ToString("D"));
        Assert.InRange(ttl!.Value.TotalSeconds, 40, 60);
    }

    [PostgresFact]
    public async Task FinalShardReadLocksFenceRevocationWhileDirectoryWriteWaits()
    {
        using var context = NewContext(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var target = await YandexLogin(client, key);
        var identity = NewIdentity();
        var body = await TelegramCode(context, key, identity, "link");
        await using var directory = await infra.Directory.OpenPrimaryConnectionAsync();
        await using var blocker = await directory.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key,0))", directory, blocker))
        {
            command.Parameters.AddWithValue("key", "tg:" + identity);
            await command.ExecuteNonQueryAsync();
        }
        var linking = Post(client, Telegram, body, key, target);
        var waiting = false;
        for (var n = 0; n < 100; n++)
        {
            await using var command = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM pg_locks WHERE locktype='advisory' AND NOT granted)", directory, blocker);
            if (await command.ExecuteScalarAsync() is true) { waiting = true; break; }
            await Task.Delay(10);
        }
        Assert.True(waiting, "Linking must reach the directory write while holding shard authorization locks.");
        var revoking = ChangeSession(target, "revoked_at=clock_timestamp()");
        await Task.Delay(50);
        Assert.False(revoking.IsCompleted);
        await blocker.CommitAsync();
        using var linked = await linking;
        Assert.Equal(HttpStatusCode.NoContent, linked.StatusCode);
        Assert.Equal(1, await revoking);
        Assert.Equal(target.UserId, await Owner("tg", identity));
        using var denied = await Post(client, Telegram, await TelegramCode(context, key, identity, "link"), key, target);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [PostgresFact]
    public async Task DirectoryCommitSurvivesLaterShardFailureAndFreshRetryIsIdempotent()
    {
        var router = new CountingRouter(infra.Router);
        using var context = new Context(infra, NewIdentity(), router: router);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        var target = await YandexLogin(client, key);
        var identity = NewIdentity();
        var before = await Snapshot(target.UserId);
        router.Transactions = 0;
        router.AfterTransaction = async () =>
        {
            if (await Owner("tg", identity) == target.UserId) throw new NpgsqlException("Synthetic lost shard commit acknowledgement", new IOException("Connection lost"));
        };
        using var uncertain = await Post(client, Telegram, await TelegramCode(context, key, identity, "link"), key, target);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, uncertain.StatusCode);
        Assert.Equal(2, router.Transactions); // Initial trust check and final write fence, no automatic retry.
        Assert.Equal(target.UserId, await Owner("tg", identity));
        router.AfterTransaction = null;
        using var retry = await Post(client, Telegram, await TelegramCode(context, key, identity, "link"), key, target);
        Assert.Equal(HttpStatusCode.NoContent, retry.StatusCode);
        Assert.Equal(before, await Snapshot(target.UserId));
    }

    private sealed class CountingRouter(IShardRouter inner) : IShardRouter
    {
        public int Transactions;
        public Func<Task>? AfterTransaction;
        public ShardRoute Resolve(string groupName, Guid entityId) => inner.Resolve(groupName, entityId);
        public async Task<T> ExecuteInTransactionAsync<T>(string groupName, Guid entityId,
            Func<NpgsqlConnection, NpgsqlTransaction, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Transactions);
            var result = await inner.ExecuteInTransactionAsync(groupName, entityId, operation, cancellationToken);
            if (AfterTransaction is not null) await AfterTransaction();
            return result;
        }
    }

    private Task<int> ChangeSession(VerifyResponse user, string assignments) => infra.Router.ExecuteInTransactionAsync("identity", user.UserId,
        async (connection, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand($"UPDATE user_sessions SET {assignments} WHERE id=@session", connection, tx);
            cmd.Parameters.AddWithValue("session", user.SessionId);
            return await cmd.ExecuteNonQueryAsync(ct);
        });

    private async Task<Guid?> Owner(string provider, string identity)
    {
        await using var connection = await infra.Directory.OpenPrimaryConnectionAsync();
        await using var cmd = new NpgsqlCommand("SELECT user_id FROM user_account_provider WHERE provider=@provider AND provider_user_id=@identity", connection);
        cmd.Parameters.AddWithValue("provider", provider);
        cmd.Parameters.AddWithValue("identity", identity);
        return await cmd.ExecuteScalarAsync() is Guid id ? id : null;
    }

    private async Task<(long DirectoryUsers, long UsersA, long UsersB, long Sessions, long Recovery)> Snapshot(Guid user)
    {
        await using var directory = await infra.Directory.OpenPrimaryConnectionAsync();
        var total = (long)(await new NpgsqlCommand("SELECT count(*) FROM user_directory", directory).ExecuteScalarAsync())!;
        var counts = new long[2];
        for (var i = 0; i < 2; i++)
        {
            await using var shard = await infra.Shards[i].OpenPrimaryConnectionAsync();
            counts[i] = (long)(await new NpgsqlCommand("SELECT count(*) FROM users", shard).ExecuteScalarAsync())!;
        }
        var (sessions, recovery) = await infra.Router.ExecuteInTransactionAsync("identity", user, async (connection, tx, ct) =>
        {
            await using var command = new NpgsqlCommand("SELECT (SELECT count(*) FROM user_sessions WHERE user_id=@user), (SELECT count(*) FROM user_recovery_keys WHERE user_id=@user)", connection, tx);
            command.Parameters.AddWithValue("user", user);
            await using var reader = await command.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            return (reader.GetInt64(0), reader.GetInt64(1));
        });
        return (total, counts[0], counts[1], sessions, recovery);
    }
}
