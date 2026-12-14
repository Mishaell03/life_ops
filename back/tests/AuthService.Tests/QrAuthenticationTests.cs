using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;
using AuthService.Controllers;
using AuthService.Models.Auth;
using AuthService.Repositories;
using AuthService.Security;
using AuthService.Services;
using AuthService.Verification;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Npgsql;
using Shared.Infrastructure.PostgreSQL.Sharding;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;
using Shared.Infrastructure.Extensions;
using Shared.Web.Security.DPoP;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.YandexVerificationTests;

namespace AuthService.Tests;

public sealed class QrAuthenticationTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    private const string WsUri = "https://localhost/auth/qr";
    private const string ApprovalUri = "https://localhost/auth/qr/approve";
    private static Context Context(AuthInfrastructure infra) => new(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
    internal static string PublicKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        bytes[31] &= 0x7f;
        return Convert.ToBase64String(bytes);
    }
    internal static DeviceTransferEnvelope Envelope() => new(QrVerificationService.CryptoVersion,
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), Convert.ToBase64String(RandomNumberGenerator.GetBytes(12)),
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)), PublicKey());

    private static async Task<VerifyResponse> SeedAsync(Context context, ProofKey key)
    {
        var device = Guid.NewGuid();
        const string uri = "https://seed.example/auth/yandex";
        var state = State(await context.Service.YandexAsync(new(device, Redirect, "en"), key.Sign(uri), uri));
        return await context.Service.YandexCallbackAsync(new(device, state, "code"), key.Sign(uri + "/callback"), uri + "/callback", null)
            ?? throw new InvalidOperationException("Login must return tokens.");
    }

    private static async Task SendAsync(WebSocket socket, object value)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value)), WebSocketMessageType.Text, true, timeout.Token);
    }

    private static async Task<JsonDocument> ReceiveAsync(WebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var buffer = new byte[16384];
        var length = 0;
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length - length), timeout.Token);
            Assert.Equal(WebSocketMessageType.Text, result.MessageType);
            length += result.Count;
        } while (!result.EndOfMessage);
        return JsonDocument.Parse(buffer.AsMemory(0, length));
    }

    private static async Task<HttpResponseMessage> ApproveAsync(HttpClient client, VerifyResponse session, ProofKey key,
        QrApprovalRequest request, string? proof = null)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, ApprovalUri) { Content = JsonContent.Create(request) };
        message.Headers.TryAddWithoutValidation("Authorization", "DPoP " + session.AccessToken);
        message.Headers.TryAddWithoutValidation("DPoP", proof ?? key.Sign(ApprovalUri, accessToken: session.AccessToken));
        return await client.SendAsync(message);
    }

    private static async Task<(WebSocket Socket, QrPayload Payload)> ConnectAsync(Microsoft.AspNetCore.Builder.WebApplication app,
        ProofKey key, string? recipient = null)
    {
        var socket = await app.GetTestServer().CreateWebSocketClient().ConnectAsync(new Uri(WsUri), CancellationToken.None);
        await SendAsync(socket, new QrInitialization(Guid.NewGuid(), "en", recipient ?? PublicKey(), key.Sign(WsUri, "GET")));
        using var challenge = await ReceiveAsync(socket);
        Assert.Equal("challenge", challenge.RootElement.GetProperty("type").GetString());
        Assert.Equal(120, challenge.RootElement.GetProperty("expires_in").GetInt32());
        return (socket, challenge.RootElement.GetProperty("qr_payload").Deserialize<QrPayload>()!);
    }

    [Fact]
    public void ExactlyTwoQrRoutesAndNoHttpInitialization()
    {
        Assert.Equal("auth/qr", typeof(QrAuthController).GetCustomAttributes(typeof(RouteAttribute), false).Cast<RouteAttribute>().Single().Template);
        var methods = typeof(QrAuthController).GetMethods();
        Assert.Single(methods, m => m.IsDefined(typeof(HttpGetAttribute), false));
        Assert.Single(methods, m => m.IsDefined(typeof(HttpPostAttribute), false));
        Assert.Null(methods.Single(m => m.Name == "Connect").GetCustomAttributes(typeof(HttpGetAttribute), false).Cast<HttpGetAttribute>().Single().Template);
        Assert.Equal("approve", methods.Single(m => m.Name == "Approve").GetCustomAttributes(typeof(HttpPostAttribute), false).Cast<HttpPostAttribute>().Single().Template);
    }

    [PostgresFact]
    public async Task CrossInstanceWebSocketLoginPreservesUserShardRecoveryAndNewKeyBinding()
    {
        using var context = Context(infra);
        using var trustedKey = new ProofKey();
        using var recipientKey = new ProofKey();
        var trusted = await SeedAsync(context, trustedKey);
        var recovery = new RecoveryKeyEntry(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32),
            RandomNumberGenerator.GetBytes(12), RandomNumberGenerator.GetBytes(16));
        await new RecoveryKeyRepository(infra.Router).CreateAsync(trusted.UserId, trusted.SessionId, recovery);
        await using var otherRedis = await infra.ConnectRedisAsync();
        await using var instanceA = await QrPipeline.StartAsync(infra, context);
        await using var instanceB = await QrPipeline.StartAsync(infra, context, otherRedis);
        using var http = instanceB.GetTestClient();
        using var vector = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(AuthInfrastructure.BackRoot, "tests/qr_transfer_vector.json")));
        var (socket, payload) = await ConnectAsync(instanceA, recipientKey, vector.RootElement.GetProperty("recipient_public_key").GetString());
        using (socket)
        {
            var envelope = vector.RootElement.GetProperty("device_transfer").Deserialize<DeviceTransferEnvelope>()!;
            var request = new QrApprovalRequest(payload.ChallengeId, payload.RecipientPublicKey, envelope);
            using var approval = await ApproveAsync(http, trusted, trustedKey, request);
            Assert.Equal(HttpStatusCode.NoContent, approval.StatusCode);
            Assert.Empty(await approval.Content.ReadAsStringAsync());
            using var completed = await ReceiveAsync(socket);
            Assert.Equal("authenticated", completed.RootElement.GetProperty("type").GetString());
            Assert.Equal(envelope, completed.RootElement.GetProperty("device_transfer").Deserialize<DeviceTransferEnvelope>());
            var auth = completed.RootElement.GetProperty("authentication");
            Assert.Equal(trusted.UserId, auth.GetProperty("user_id").GetGuid());
            Assert.Equal("DPoP", auth.GetProperty("token_type").GetString());
            Assert.Equal(JsonValueKind.Null, auth.GetProperty("recovery_key").ValueKind);
            using var jwt = JsonDocument.Parse(JwkThumbprint.Decode(auth.GetProperty("access_token").GetString()!.Split('.')[1]));
            Assert.Equal(JwkThumbprint.Encode(recipientKey.Thumbprint), jwt.RootElement.GetProperty("cnf").GetProperty("jkt").GetString());
            var newSession = auth.GetProperty("session_id").GetGuid();
            await infra.Router.ExecuteInTransactionAsync("identity", trusted.UserId, async (connection, transaction, ct) =>
            {
                await using var command = new NpgsqlCommand("SELECT provider,is_verified,device_id,auth_key_thumbprint FROM user_sessions WHERE id=@id AND user_id=@user", connection, transaction);
                command.Parameters.AddWithValue("id", newSession);
                command.Parameters.AddWithValue("user", trusted.UserId);
                await using var reader = await command.ExecuteReaderAsync(ct);
                Assert.True(await reader.ReadAsync(ct));
                Assert.Equal("qr", reader.GetString(0));
                Assert.False(reader.GetBoolean(1));
                Assert.Equal(payload.DeviceId.ToString("D"), reader.GetString(2));
                Assert.Equal(recipientKey.Thumbprint, reader.GetFieldValue<byte[]>(3));
                return true;
            });
            var recovered = await new RecoveryKeyRepository(infra.Router).FindAsync(trusted.UserId);
            Assert.Equal(recovery.EncryptedMasterKey, recovered!.EncryptedMasterKey);
            var sessions = new SessionRepository(infra.Router, context.Config);
            Assert.NotNull(await sessions.RefreshAsync(auth.GetProperty("refresh_token").GetString()!, recipientKey.Thumbprint));
            Assert.Null(await sessions.RefreshAsync(auth.GetProperty("refresh_token").GetString()!, trustedKey.Thumbprint));
            Assert.Equal("consumed", await infra.Redis.GetDatabase().HashGetAsync("auth:qr:challenge:" + payload.ChallengeId, "state"));
            Assert.True((await infra.Redis.GetDatabase().HashGetAsync("auth:qr:challenge:" + payload.ChallengeId, "refresh_token")).IsNull);
            using var duplicate = await ApproveAsync(http, trusted, trustedKey, request);
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        }
    }

    [PostgresFact]
    public async Task SubstitutedKeyUnauthorizedApprovalAndProofReplayPreservePendingChallenge()
    {
        using var context = Context(infra);
        using var trustedKey = new ProofKey();
        using var recipientKey = new ProofKey();
        var trusted = await SeedAsync(context, trustedKey);
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var http = app.GetTestClient();
        var (socket, payload) = await ConnectAsync(app, recipientKey);
        using (socket)
        {
            var request = new QrApprovalRequest(payload.ChallengeId, payload.RecipientPublicKey, Envelope());
            using var unauthorized = await http.PostAsJsonAsync(ApprovalUri, request);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
            var proof = trustedKey.Sign(ApprovalUri, accessToken: trusted.AccessToken);
            using var substituted = await ApproveAsync(http, trusted, trustedKey, request with { RecipientPublicKey = PublicKey() }, proof);
            Assert.Equal(HttpStatusCode.BadRequest, substituted.StatusCode);
            Assert.Equal("pending", await infra.Redis.GetDatabase().HashGetAsync("auth:qr:challenge:" + payload.ChallengeId, "state"));
            using var replayed = await ApproveAsync(http, trusted, trustedKey, request, proof);
            Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
            using var valid = await ApproveAsync(http, trusted, trustedKey, request);
            Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
            using var completed = await ReceiveAsync(socket);
            Assert.Equal("authenticated", completed.RootElement.GetProperty("type").GetString());
        }
    }

    [PostgresFact]
    public async Task ConcurrentApprovalsCreateOnlyOneSession()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        using var newKey = new ProofKey();
        var trusted = await SeedAsync(context, key);
        await using var a = await QrPipeline.StartAsync(infra, context);
        await using var b = await QrPipeline.StartAsync(infra, context);
        using var client = b.GetTestClient();
        var (socket, payload) = await ConnectAsync(a, newKey);
        using (socket)
        {
            var request = new QrApprovalRequest(payload.ChallengeId, payload.RecipientPublicKey, Envelope());
            // ECDsa signing happens before parallel I/O; no concurrent access to the test key.
            var proofs = Enumerable.Range(0, 8).Select(_ => key.Sign(ApprovalUri, accessToken: trusted.AccessToken)).ToArray();
            var responses = await Task.WhenAll(proofs.Select(proof => ApproveAsync(client, trusted, key, request, proof)));
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
            Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
            foreach (var response in responses) response.Dispose();
            using var completed = await ReceiveAsync(socket);
            Assert.Equal("authenticated", completed.RootElement.GetProperty("type").GetString());
            Assert.Equal(1L, await QrSessionCount(trusted.UserId));
        }
    }

    [PostgresFact]
    public async Task CurrentSessionAndAccountStateAreRequiredAtApprovalAndCompletion()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var trusted = await SeedAsync(context, key);
        var approver = new QrApprover(trusted.UserId, trusted.SessionId, key.Thumbprint);
        var service = new QrAuthenticationService(new(infra.Redis), infra.Redis,
            new(new(infra.Redis.GetDatabase())), new(infra.Router, context.Config), context.Service, context.Config);
        foreach (var change in new[]
        {
            "is_verified=false", "revoked_at=clock_timestamp()", "expires_at=clock_timestamp()-interval '1 second'"
        })
        {
            var (lease, payload) = await ChallengeAsync();
            try
            {
                await ChangeSession(trusted, change);
                await Error("FORBIDDEN", () => service.ApproveAsync(approver, new(payload.ChallengeId, payload.RecipientPublicKey, Envelope()), CancellationToken.None));
                Assert.Equal("pending", await infra.Redis.GetDatabase().HashGetAsync("auth:qr:challenge:" + payload.ChallengeId, "state"));
                // Completion must also recheck, even when Redis holds a previously valid approval.
                await ChangeSession(trusted, "is_verified=true, revoked_at=NULL, expires_at=clock_timestamp()+interval '1 day'");
                var store = new QrVerificationService(infra.Redis);
                await service.ApproveAsync(approver, new(payload.ChallengeId, payload.RecipientPublicKey, Envelope()), CancellationToken.None);
                var approved = await store.ConsumeAsync(lease, payload);
                await ChangeSession(trusted, change);
                await Error("FORBIDDEN", () => context.Service.CreateQrSessionAsync(approved!.Approver, Guid.NewGuid(),
                    new(payload.DeviceId, "en", payload.RecipientPublicKey, ""), RandomNumberGenerator.GetBytes(32), null, CancellationToken.None));
                await ChangeSession(trusted, "is_verified=true, revoked_at=NULL, expires_at=clock_timestamp()+interval '1 day'");
            }
            finally { await new QrVerificationService(infra.Redis).ReleaseAsync(lease, null, payload); }
        }
        Assert.Equal(0L, await QrSessionCount(trusted.UserId));
        var (blockedLease, blockedPayload) = await ChallengeAsync();
        try
        {
            await service.ApproveAsync(approver, new(blockedPayload.ChallengeId, blockedPayload.RecipientPublicKey, Envelope()), CancellationToken.None);
            var approved = await new QrVerificationService(infra.Redis).ConsumeAsync(blockedLease, blockedPayload);
            await infra.Router.ExecuteInTransactionAsync("identity", trusted.UserId, async (connection, transaction, ct) =>
            {
                await using var cmd = new NpgsqlCommand("UPDATE users SET is_blocked=true WHERE user_id=@id", connection, transaction);
                cmd.Parameters.AddWithValue("id", trusted.UserId);
                return await cmd.ExecuteNonQueryAsync(ct);
            });
            await Error("FORBIDDEN", () => context.Service.CreateQrSessionAsync(approved!.Approver, Guid.NewGuid(),
                new(blockedPayload.DeviceId, "en", blockedPayload.RecipientPublicKey, ""), RandomNumberGenerator.GetBytes(32), null, CancellationToken.None));
            await Error("FORBIDDEN", () => service.ApproveAsync(approver, new(blockedPayload.ChallengeId, blockedPayload.RecipientPublicKey, Envelope()), CancellationToken.None));
        }
        finally { await new QrVerificationService(infra.Redis).ReleaseAsync(blockedLease, null, blockedPayload); }
    }

    [PostgresFact]
    public async Task WebSocketDisconnectInvalidFramesOriginsAndDpopReplayCleanUp()
    {
        using var context = Context(infra);
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var key = new ProofKey();
        var client = app.GetTestServer().CreateWebSocketClient();
        client.ConfigureRequest = request => request.Headers.Origin = "https://evil.example";
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConnectAsync(new Uri(WsUri), CancellationToken.None));
        client = app.GetTestServer().CreateWebSocketClient();
        var proof = key.Sign(WsUri, "GET");
        using (var socket = await client.ConnectAsync(new Uri(WsUri), CancellationToken.None))
        {
            await SendAsync(socket, new QrInitialization(Guid.NewGuid(), "en", PublicKey(), proof));
            using var challenge = await ReceiveAsync(socket);
            var id = challenge.RootElement.GetProperty("qr_payload").GetProperty("challenge_id").GetString();
            // A second frame is a protocol violation and forces cleanup without session creation.
            await SendAsync(socket, new { type = "status" });
            using var error = await ReceiveAsync(socket);
            Assert.Equal("BAD_REQUEST", error.RootElement.GetProperty("error").GetProperty("code").GetString());
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
            await AssertChallengeRemoved(id!);
        }
        using (var replay = await client.ConnectAsync(new Uri(WsUri), CancellationToken.None))
        {
            await SendAsync(replay, new QrInitialization(Guid.NewGuid(), "en", PublicKey(), proof));
            using var error = await ReceiveAsync(replay);
            Assert.Equal("AUTH_INVALID_DPOP_PROOF", error.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
        var (disconnected, payload) = await ConnectAsync(app, key);
        using (disconnected)
        {
            await disconnected.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
            await AssertChallengeRemoved(payload.ChallengeId);
        }
    }

    [PostgresFact]
    public async Task DatabaseFailuresAndUnknownCommitsNeverRetryOrLeaveKnownUndeliveredSessionsActive()
    {
        foreach (var unknownCommit in new[] { false, true })
        {
            var router = new FaultRouter(infra.Router);
            using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(), router: router);
            using var key = new ProofKey();
            using var newKey = new ProofKey();
            var trusted = await SeedAsync(context, key);
            router.CreationAttempts = 0;
            await using var app = await QrPipeline.StartAsync(infra, context, sessions: new(router, context.Config));
            using var client = app.GetTestClient();
            var (socket, payload) = await ConnectAsync(app, newKey);
            using (socket)
            {
                router.FailBeforeCreate = !unknownCommit;
                router.ThrowAfterCreate = unknownCommit;
                using var approval = await ApproveAsync(client, trusted, key, new(payload.ChallengeId, payload.RecipientPublicKey, Envelope()));
                Assert.Equal(HttpStatusCode.NoContent, approval.StatusCode);
                using var error = await ReceiveAsync(socket);
                Assert.Equal("SERVICE_UNAVAILABLE", error.RootElement.GetProperty("error").GetProperty("code").GetString());
                Assert.Equal(1, router.CreationAttempts);
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                Assert.Equal("consumed", await infra.Redis.GetDatabase().HashGetAsync("auth:qr:challenge:" + payload.ChallengeId, "state"));
                if (unknownCommit) await AssertRevoked(trusted.UserId, router.Created!.Session.SessionId);
                else Assert.Equal(0L, await QrSessionCount(trusted.UserId));
            }
        }
    }

    [PostgresFact]
    public async Task DisconnectionAfterCommitRevokesKnownUndeliveredSession()
    {
        var router = new FaultRouter(infra.Router);
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(), router: router);
        using var key = new ProofKey();
        using var newKey = new ProofKey();
        var trusted = await SeedAsync(context, key);
        router.CreationAttempts = 0;
        await using var app = await QrPipeline.StartAsync(infra, context, sessions: new(router, context.Config));
        using var client = app.GetTestClient();
        var (socket, payload) = await ConnectAsync(app, newKey);
        using (socket)
        {
            router.AfterCreated = () => { socket.Abort(); return Task.CompletedTask; };
            using var approval = await ApproveAsync(client, trusted, key, new(payload.ChallengeId, payload.RecipientPublicKey, Envelope()));
            Assert.Equal(HttpStatusCode.NoContent, approval.StatusCode);
            await router.CreationCompleted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await AssertRevoked(trusted.UserId, router.Created!.Session.SessionId);
            Assert.Equal(1, router.CreationAttempts);
        }
    }

    [PostgresFact]
    public async Task FrozenBucketAndDatabaseFailureAtApprovalPreserveChallenge()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var trusted = await SeedAsync(context, key);
        var approver = new QrApprover(trusted.UserId, trusted.SessionId, key.Thumbprint);
        var (lease, payload) = await ChallengeAsync();
        var request = new QrApprovalRequest(payload.ChallengeId, payload.RecipientPublicKey, Envelope());
        var route = infra.Router.Resolve("identity", trusted.UserId);
        var source = infra.Shards[route.ConnectionKey == "a" ? 0 : 1];
        var verification = new QrVerificationService(infra.Redis);
        var service = new QrAuthenticationService(verification, infra.Redis, new(new(infra.Redis.GetDatabase())),
            new(infra.Router, context.Config), context.Service, context.Config);
        try
        {
            await AuthInfrastructure.Execute(source, $"UPDATE bucket_ownership SET status='frozen' WHERE bucket_id={route.BucketId}");
            await Error("SERVICE_UNAVAILABLE", () => service.ApproveAsync(approver, request, CancellationToken.None));
            Assert.Equal("pending", await infra.Redis.GetDatabase().HashGetAsync("auth:qr:challenge:" + payload.ChallengeId, "state"));
            await Error("SERVICE_UNAVAILABLE", () => context.Service.CreateQrSessionAsync(approver, Guid.NewGuid(),
                new(payload.DeviceId, "en", payload.RecipientPublicKey, ""), RandomNumberGenerator.GetBytes(32), null, CancellationToken.None));
        }
        finally { await AuthInfrastructure.Execute(source, $"UPDATE bucket_ownership SET status='active' WHERE bucket_id={route.BucketId}"); }
        var failed = new QrAuthenticationService(verification, infra.Redis, new(new(infra.Redis.GetDatabase())),
            new(new FaultRouter(infra.Router) { FailAll = true }, context.Config), context.Service, context.Config);
        await Error("SERVICE_UNAVAILABLE", () => failed.ApproveAsync(approver, request, CancellationToken.None));
        Assert.Equal("pending", await infra.Redis.GetDatabase().HashGetAsync("auth:qr:challenge:" + payload.ChallengeId, "state"));
        await verification.ReleaseAsync(lease, null, payload);
    }

    [PostgresFact]
    public async Task RedisLossFailsClosedOnWebSocketAndApproval()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var trusted = await SeedAsync(context, key);
        var isolated = new AuthInfrastructure();
        try
        {
            await isolated.InitializeAsync();
            await using var separateConnection = await isolated.ConnectRedisAsync();
            await using var app = await QrPipeline.StartAsync(infra, context, separateConnection);
            using var newKey = new ProofKey();
            var (socket, payload) = await ConnectAsync(app, newKey);
            using (socket)
            {
                await isolated.DisposeAsync(); // Only this test's private Redis/PostgreSQL processes are stopped.
                using var error = await ReceiveAsync(socket);
                Assert.Equal("SERVICE_UNAVAILABLE", error.RootElement.GetProperty("error").GetProperty("code").GetString());
                var service = new QrAuthenticationService(new(separateConnection), separateConnection,
                    new(new(infra.Redis.GetDatabase())), new(infra.Router, context.Config), context.Service, context.Config);
                await Error("SERVICE_UNAVAILABLE", () => service.ApproveAsync(new(trusted.UserId, trusted.SessionId, key.Thumbprint),
                    new(payload.ChallengeId, payload.RecipientPublicKey, Envelope()), CancellationToken.None));
            }
        }
        finally { await isolated.DisposeAsync(); }
    }

    [PostgresFact]
    public async Task InitializationTimeoutMessageBoundAndBrowserOriginContract()
    {
        using var context = Context(infra);
        context.Config["AUTH_QR_ALLOWED_ORIGINS"] = "https://client.example";
        await using var app = await QrPipeline.StartAsync(infra, context);
        var client = app.GetTestServer().CreateWebSocketClient();
        client.ConfigureRequest = request => request.Headers.Origin = "https://client.example";
        using (var idle = await client.ConnectAsync(new Uri(WsUri), CancellationToken.None))
        {
            using var error = await ReceiveAsync(idle);
            Assert.Equal("AUTH_CODE_EXPIRED", error.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
        using (var oversized = await client.ConnectAsync(new Uri(WsUri), CancellationToken.None))
        {
            await SendAsync(oversized, new { unexpected = new string('x', 8192) });
            using var error = await ReceiveAsync(oversized);
            Assert.Equal("BAD_REQUEST", error.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
        using (var invalidProof = await client.ConnectAsync(new Uri(WsUri), CancellationToken.None))
        {
            await SendAsync(invalidProof, new QrInitialization(Guid.NewGuid(), "en", PublicKey(), ""));
            using var error = await ReceiveAsync(invalidProof);
            Assert.Equal("AUTH_INVALID_DPOP_PROOF", error.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
    }

    [PostgresFact]
    public async Task YandexHttpInitializationEnforcesValidatedKeyQuotaAcrossDeviceIds()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var client = app.GetTestClient();
        const string uri = "https://localhost/auth/yandex";
        for (var n = 0; n < 11; n++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, uri)
            { Content = JsonContent.Create(new YandexAuthorizationRequest(Guid.NewGuid(), Redirect, "en")) };
            message.Headers.TryAddWithoutValidation("DPoP", key.Sign(uri));
            message.Headers.TryAddWithoutValidation("X-Forwarded-For", $"192.0.2.{n + 1}");
            using var response = await client.SendAsync(message);
            Assert.Equal(n < 10 ? HttpStatusCode.OK : HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }

    [PostgresFact]
    public async Task ExpiredWebSocketChallengeCannotBeAuthorizedByPubSubNotification()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context);
        var (socket, payload) = await ConnectAsync(app, key);
        using (socket)
        {
            await infra.Redis.GetDatabase().KeyExpireAsync("auth:qr:challenge:" + payload.ChallengeId, TimeSpan.FromMilliseconds(1));
            await Task.Delay(20);
            await infra.Redis.GetSubscriber().PublishAsync(QrVerificationService.Channel(payload.ChallengeId), "approved");
            using var error = await ReceiveAsync(socket);
            Assert.Equal("AUTH_CODE_EXPIRED", error.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
    }

    private async Task AssertRevoked(Guid user, Guid session)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var revoked = await infra.Router.ExecuteInTransactionAsync("identity", user, async (connection, transaction, ct) =>
            {
                await using var cmd = new NpgsqlCommand("SELECT revoked_at IS NOT NULL FROM user_sessions WHERE user_id=@user AND id=@session", connection, transaction);
                cmd.Parameters.AddWithValue("user", user);
                cmd.Parameters.AddWithValue("session", session);
                return await cmd.ExecuteScalarAsync(ct) is true;
            });
            if (revoked) return;
            await Task.Delay(20);
        }
        Assert.Fail("Known undelivered session was not revoked.");
    }

    private sealed class FaultRouter(IShardRouter inner) : IShardRouter
    {
        public bool FailAll;
        public bool FailBeforeCreate;
        public bool ThrowAfterCreate;
        public int CreationAttempts;
        public SessionCreationResult? Created;
        public Func<Task>? AfterCreated;
        public TaskCompletionSource CreationCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ShardRoute Resolve(string groupName, Guid entityId) => inner.Resolve(groupName, entityId);
        public async Task<T> ExecuteInTransactionAsync<T>(string groupName, Guid entityId,
            Func<NpgsqlConnection, NpgsqlTransaction, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
        {
            if (typeof(T) == typeof(SessionCreationResult)) CreationAttempts++;
            if (FailAll || FailBeforeCreate && typeof(T) == typeof(SessionCreationResult)) throw new NpgsqlException("Synthetic unavailable database", new IOException("Connection lost"));
            var result = await inner.ExecuteInTransactionAsync(groupName, entityId, operation, cancellationToken);
            if (result is SessionCreationResult session && FailBeforeCreate == false && (ThrowAfterCreate || AfterCreated is not null))
            {
                Created = session;
                if (AfterCreated is not null) await AfterCreated();
                CreationCompleted.TrySetResult();
                if (ThrowAfterCreate) throw new NpgsqlException("Synthetic unknown commit result", new IOException("Connection lost"));
            }
            return result;
        }
    }

    private async Task<(string Lease, QrPayload Payload)> ChallengeAsync()
    {
        var service = new QrVerificationService(infra.Redis);
        var lease = QrVerificationService.NewId();
        await service.AcquireConnectionAsync(lease, null);
        var payload = await service.CreateAsync(lease, new(Guid.NewGuid(), "en", PublicKey(), ""), RandomNumberGenerator.GetBytes(32));
        return (lease, payload);
    }

    private async Task AssertChallengeRemoved(string id)
    {
        // The close handshake can finish before the server's finally block releases Redis resources.
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (!await infra.Redis.GetDatabase().KeyExistsAsync("auth:qr:challenge:" + id)) return;
            await Task.Delay(10);
        }
        Assert.False(await infra.Redis.GetDatabase().KeyExistsAsync("auth:qr:challenge:" + id));
    }

    private Task<int> ChangeSession(VerifyResponse trusted, string assignments) =>
        infra.Router.ExecuteInTransactionAsync("identity", trusted.UserId, async (connection, transaction, ct) =>
        {
            await using var cmd = new NpgsqlCommand($"UPDATE user_sessions SET {assignments} WHERE id=@id AND user_id=@user", connection, transaction);
            cmd.Parameters.AddWithValue("id", trusted.SessionId);
            cmd.Parameters.AddWithValue("user", trusted.UserId);
            return await cmd.ExecuteNonQueryAsync(ct);
        });

    private Task<long> QrSessionCount(Guid user) => infra.Router.ExecuteInTransactionAsync("identity", user,
        async (connection, transaction, ct) =>
        {
            await using var cmd = new NpgsqlCommand("SELECT count(*) FROM user_sessions WHERE user_id=@user AND provider='qr'", connection, transaction);
            cmd.Parameters.AddWithValue("user", user);
            return (long)(await cmd.ExecuteScalarAsync(ct))!;
        });
}
