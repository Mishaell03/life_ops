using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using AuthService.Models.Auth;
using Microsoft.AspNetCore.TestHost;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;

namespace AuthService.Tests;

public sealed class RecoveryMigrationTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    private static Context Context(AuthInfrastructure infra) => new(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
    internal static RecoveryKeyPayload Payload() => new(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32),
        RandomNumberGenerator.GetBytes(12), RandomNumberGenerator.GetBytes(16));

    [PostgresFact]
    public async Task CreateReadAndAgeRestrictedUpdateUseExistingRecoveryRowAndContract()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var http = app.GetTestClient();
        using var missing = await Send(http, HttpMethod.Get, "/auth/recovery", session, key);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var payload = Payload();
        using var created = await Send(http, HttpMethod.Post, "/auth/recovery", session, key, payload);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var duplicate = await Send(http, HttpMethod.Post, "/auth/recovery", session, key, payload);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode); // Existing C# idempotent creation is preserved.
        using var conflict = await Send(http, HttpMethod.Post, "/auth/recovery", session, key, Payload());
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var get = await Send(http, HttpMethod.Get, "/auth/recovery", session, key);
        Assert.Equal(payload.EncryptedMasterKey, (await get.Content.ReadFromJsonAsync<RecoveryKeyPayload>())!.EncryptedMasterKey);
        using var recent = await Send(http, HttpMethod.Put, "/auth/recovery", session, key, Payload());
        Assert.Equal(HttpStatusCode.Forbidden, recent.StatusCode);
        await ChangeSession(infra, session, "created_at=clock_timestamp()-interval '4 days', is_verified=false");
        using var unverified = await Send(http, HttpMethod.Put, "/auth/recovery", session, key, Payload());
        Assert.Equal(HttpStatusCode.Forbidden, unverified.StatusCode);
        await ChangeSession(infra, session, "is_verified=true");
        var replacement = Payload();
        using var updated = await Send(http, HttpMethod.Put, "/auth/recovery", session, key, replacement);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var read = await Send(http, HttpMethod.Get, "/auth/recovery", session, key);
        var actual = (await read.Content.ReadFromJsonAsync<RecoveryKeyPayload>())!;
        Assert.Equal(replacement.Salt, actual.Salt);
        Assert.Equal(replacement.EncryptedMasterKey, actual.EncryptedMasterKey);
        Assert.Equal(replacement.Nonce, actual.Nonce);
        Assert.Equal(replacement.Tag, actual.Tag);
    }

    [PostgresFact]
    public async Task ConcurrentCreationAndUpdatesNeverMixPayloadOrBypassAgeChecks()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var http = app.GetTestClient();
        var a = Payload(); var b = Payload();
        var p1 = key.Sign("https://localhost/auth/recovery", "POST", session.AccessToken);
        var p2 = key.Sign("https://localhost/auth/recovery", "POST", session.AccessToken);
        var creations = await Task.WhenAll(Send(http, HttpMethod.Post, "/auth/recovery", session, key, a, p1),
            Send(http, HttpMethod.Post, "/auth/recovery", session, key, b, p2));
        Assert.Single(creations, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(creations, r => r.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in creations) response.Dispose();
        await ChangeSession(infra, session, "created_at=clock_timestamp()-interval '4 days'");
        p1 = key.Sign("https://localhost/auth/recovery", "PUT", session.AccessToken);
        p2 = key.Sign("https://localhost/auth/recovery", "PUT", session.AccessToken);
        var updates = await Task.WhenAll(Send(http, HttpMethod.Put, "/auth/recovery", session, key, a, p1),
            Send(http, HttpMethod.Put, "/auth/recovery", session, key, b, p2));
        Assert.All(updates, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        foreach (var response in updates) response.Dispose();
        using var read = await Send(http, HttpMethod.Get, "/auth/recovery", session, key);
        var result = (await read.Content.ReadFromJsonAsync<RecoveryKeyPayload>())!;
        var winner = result.Salt.SequenceEqual(a.Salt) ? a : b;
        Assert.Equal(winner.EncryptedMasterKey, result.EncryptedMasterKey);
        Assert.Equal(winner.Nonce, result.Nonce);
        Assert.Equal(winner.Tag, result.Tag);
    }

    [PostgresFact]
    public async Task InvalidPayloadAndCurrentSessionAuthorizationFailClosed()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        using var wrong = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var http = app.GetTestClient();
        using var invalid = await Send(http, HttpMethod.Post, "/auth/recovery", session, key, Payload() with { Salt = new byte[8] });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        using var wrongKey = await Send(http, HttpMethod.Get, "/auth/recovery", session, wrong);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKey.StatusCode);
        foreach (var mutation in new[] { "revoked_at=clock_timestamp()", "expires_at=clock_timestamp()-interval '1 second'" })
        {
            await ChangeSession(infra, session, mutation);
            foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Put })
            {
                using var denied = await Send(http, method, "/auth/recovery", session, key, method == HttpMethod.Get ? null : Payload());
                Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            }
            await ChangeSession(infra, session, "revoked_at=NULL, expires_at=clock_timestamp()+interval '1 day'");
        }
        await infra.Router.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
        {
            await using var command = new Npgsql.NpgsqlCommand("UPDATE users SET is_blocked=true WHERE user_id=@user", connection, tx);
            command.Parameters.AddWithValue("user", session.UserId);
            return await command.ExecuteNonQueryAsync(ct);
        });
        using var blockedGet = await Send(http, HttpMethod.Get, "/auth/recovery", session, key);
        Assert.Equal(HttpStatusCode.Forbidden, blockedGet.StatusCode);
    }
}
