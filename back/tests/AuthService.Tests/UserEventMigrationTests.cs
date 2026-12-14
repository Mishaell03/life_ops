using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using AuthService.Models.Auth;
using Microsoft.AspNetCore.TestHost;
using Npgsql;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Logging.Models;
using System.Net.WebSockets;
using Shared.Infrastructure.GeoIp;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;
using static AuthService.Tests.YandexVerificationTests;

namespace AuthService.Tests;

public sealed class UserEventMigrationTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    [PostgresFact]
    public async Task GeoIpFailurePreservesSuccessAndChallengeHasOneActualFailureEvent()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        var session = await Login(context, key);
        var logger = new RecordingLogger();
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true, eventLogger: logger, geoIp: new BrokenGeo());
        using var http = app.GetTestClient();
        using var create = await Send(http, HttpMethod.Post, "/auth/recovery", session, key, RecoveryMigrationTests.Payload());
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        var success = Assert.Single(logger.Events);
        Assert.Equal(session.UserId, success.UserId);
        Assert.Equal(session.SessionId, success.SessionId);
        Assert.Equal((short)200, success.HttpStatusCode);
        logger.Events.Clear();
        using var challenge = await http.PostAsJsonAsync("/auth/telegram", new TelegramVerificationRequest(Guid.NewGuid(), "123456", "en", "link"));
        Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
        var failure = Assert.Single(logger.Events);
        Assert.Equal((short)401, failure.HttpStatusCode);
        Assert.Equal("UNAUTHORIZED", failure.ErrorCode);
    }

    private sealed class BrokenGeo : IGeoIpService
    {
        public GeoIpResult Resolve(IPAddress? ip) => throw new InvalidOperationException("SENSITIVE_GEOIP_ERROR");
    }
    private sealed class RecordingLogger : IEventLogger
    {
        public List<UserEvent> Events { get; } = [];
        public Task LogUserEventAsync(UserEvent userEvent, CancellationToken cancellationToken = default) { Events.Add(userEvent); return Task.CompletedTask; }
        public Task LogServerErrorAsync(ServerError error, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    [PostgresFact]
    public async Task HttpSuccessAndLocalizedErrorsPersistSafeUserEventsInEventsDomain()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true);
        using var http = app.GetTestClient();
        const string initUri = "https://localhost/auth/yandex";
        var device = Guid.NewGuid();
        using var init = new HttpRequestMessage(HttpMethod.Post, initUri)
        { Content = System.Net.Http.Json.JsonContent.Create(new YandexAuthorizationRequest(device, Redirect, "ru")) };
        init.Headers.TryAddWithoutValidation("DPoP", key.Sign(initUri));
        using var initialized = await http.SendAsync(init);
        using var link = JsonDocument.Parse(await initialized.Content.ReadAsStringAsync());
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(link.RootElement.GetProperty("authorization_url").GetString()!).Query)["state"].ToString();
        const string callbackUri = initUri + "/callback";
        using var callback = new HttpRequestMessage(HttpMethod.Post, callbackUri)
        { Content = System.Net.Http.Json.JsonContent.Create(new YandexCallbackRequest(device, state, "SYNTHETIC_CODE_DO_NOT_LOG")) };
        var proof = key.Sign(callbackUri);
        callback.Headers.TryAddWithoutValidation("DPoP", proof);
        using var loggedIn = await http.SendAsync(callback);
        Assert.Equal(HttpStatusCode.OK, loggedIn.StatusCode);
        using var json = JsonDocument.Parse(await loggedIn.Content.ReadAsStringAsync());
        var r = json.RootElement;
        var session = new VerifyResponse(new(r.GetProperty("access_token").GetString()!, r.GetProperty("refresh_token").GetString()!,
            "DPoP", r.GetProperty("user_id").GetGuid(), r.GetProperty("session_id").GetGuid(), r.GetProperty("session_expires_at").GetDateTime()), null);
        using var missing = await Send(http, HttpMethod.Get, "/auth/recovery", session, key);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var error = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
        Assert.Equal("Ресурс не найден", error.RootElement.GetProperty("error").GetProperty("message").GetString());
        var payload = RecoveryMigrationTests.Payload();
        using var created = await Send(http, HttpMethod.Post, "/auth/recovery", session, key, payload);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var fetched = await Send(http, HttpMethod.Get, "/auth/recovery", session, key);
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        using var recent = await Send(http, HttpMethod.Put, "/auth/recovery", session, key, RecoveryMigrationTests.Payload());
        Assert.Equal(HttpStatusCode.Forbidden, recent.StatusCode);
        await using var connection = await infra.Events.OpenPrimaryConnectionAsync();
        await using var cmd = new NpgsqlCommand("SELECT row_to_json(e)::text FROM user_event_logs e ORDER BY id", connection);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
        Assert.Contains(rows, row => row.Contains("YANDEX_LOGIN_SUCCESS") && row.Contains(session.UserId.ToString()) && row.Contains(device.ToString()));
        Assert.Contains(rows, row => row.Contains("RECOVERY_KEY_CREATED") && row.Contains(session.SessionId.ToString()));
        Assert.Contains(rows, row => row.Contains("RECOVERY_KEY_GET"));
        Assert.Contains(rows, row => row.Contains("NOT_FOUND"));
        Assert.Contains(rows, row => row.Contains("FORBIDDEN"));
        var all = string.Join('\n', rows);
        foreach (var secret in new[] { session.AccessToken, session.RefreshToken, proof, "SYNTHETIC_CODE_DO_NOT_LOG",
                     Convert.ToBase64String(payload.EncryptedMasterKey), state })
            Assert.DoesNotContain(secret, all);
    }

    [PostgresFact]
    public async Task LoggingFailureDoesNotRollBackSuccessfulOperationOrExposeExceptionDetails()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true, eventLogger: new FailingLogger());
        using var http = app.GetTestClient();
        using var create = await Send(http, HttpMethod.Post, "/auth/recovery", session, key, RecoveryMigrationTests.Payload());
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        using var get = await Send(http, HttpMethod.Get, "/auth/recovery", session, key);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using var failure = await Send(http, HttpMethod.Put, "/auth/recovery", session, key, RecoveryMigrationTests.Payload());
        Assert.Equal(HttpStatusCode.Forbidden, failure.StatusCode);
        Assert.DoesNotContain("SYNTHETIC_LOGGING_SECRET", await failure.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task QrWebSocketAuditsLifecycleWithoutLoggingTransferMaterial()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var trustedKey = new ProofKey();
        using var recipientKey = new ProofKey();
        var trusted = await Login(context, trustedKey);
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true);
        using var http = app.GetTestClient();
        using var ws = await app.GetTestServer().CreateWebSocketClient().ConnectAsync(new Uri("https://localhost/auth/qr"), CancellationToken.None);
        var device = Guid.NewGuid();
        var publicKey = QrAuthenticationTests.PublicKey();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await ws.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(new QrInitialization(device, "en", publicKey,
            recipientKey.Sign("https://localhost/auth/qr", "GET")))), WebSocketMessageType.Text, true, timeout.Token);
        var bytes = new byte[16384];
        var first = await ws.ReceiveAsync(new ArraySegment<byte>(bytes), timeout.Token);
        using var challenge = JsonDocument.Parse(bytes.AsMemory(0, first.Count));
        var id = challenge.RootElement.GetProperty("qr_payload").GetProperty("challenge_id").GetString()!;
        var envelope = QrAuthenticationTests.Envelope();
        using var approved = await Send(http, HttpMethod.Post, "/auth/qr/approve", trusted, trustedKey, new QrApprovalRequest(id, publicKey, envelope));
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        var second = await ws.ReceiveAsync(new ArraySegment<byte>(bytes), timeout.Token);
        using var complete = JsonDocument.Parse(bytes.AsMemory(0, second.Count));
        Assert.Equal("authenticated", complete.RootElement.GetProperty("type").GetString());
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", timeout.Token);
        var rows = new List<string>();
        for (var n = 0; n < 100; n++)
        {
            rows.Clear();
            await using var connection = await infra.Events.OpenPrimaryConnectionAsync();
            await using var command = new NpgsqlCommand("SELECT row_to_json(e)::text FROM user_event_logs e WHERE device_id=@device", connection);
            command.Parameters.AddWithValue("device", device.ToString("D"));
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
            if (rows.Any(row => row.Contains("QR_WS_DISCONNECTED"))) break;
            await Task.Delay(10);
        }
        Assert.Contains(rows, row => row.Contains("QR_WS_CONNECTED") && row.Contains("WEBSOCKET"));
        Assert.Contains(rows, row => row.Contains("SUCCESS_QR_WS") && row.Contains(trusted.UserId.ToString()));
        Assert.Contains(rows, row => row.Contains("QR_WS_DISCONNECTED"));
        var all = string.Join('\n', rows);
        Assert.DoesNotContain(envelope.EncryptedMasterKey, all);
        Assert.DoesNotContain(id, all);
        Assert.DoesNotContain(complete.RootElement.GetProperty("authentication").GetProperty("refresh_token").GetString()!, all);
    }

    private sealed class FailingLogger : IEventLogger
    {
        public Task LogUserEventAsync(UserEvent userEvent, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("SYNTHETIC_LOGGING_SECRET");
        public Task LogServerErrorAsync(ServerError error, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("SYNTHETIC_LOGGING_SECRET");
    }
}
