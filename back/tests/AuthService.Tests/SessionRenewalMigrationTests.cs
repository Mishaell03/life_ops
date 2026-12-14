using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AuthService.Models.Auth;
using Microsoft.AspNetCore.TestHost;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;

namespace AuthService.Tests;

public sealed class SessionRenewalMigrationTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    private const string Uri = "https://localhost/auth/refresh";
    private static Context Context(AuthInfrastructure infra) => new(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());

    private static async Task<HttpResponseMessage> Refresh(HttpClient http, ProofKey key, string token, bool renew = false, string? proof = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Uri)
        { Content = System.Net.Http.Json.JsonContent.Create(new RefreshRequest(token, renew)) };
        request.Headers.TryAddWithoutValidation("DPoP", proof ?? key.Sign(Uri));
        return await http.SendAsync(request);
    }

    [PostgresFact]
    public async Task OrdinaryRefreshPreservesLifetimeAndEligibleRenewalRotatesCredentialWithoutNewSession()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true);
        using var http = app.GetTestClient();
        using var regular = await Refresh(http, key, session.RefreshToken);
        using var ordinary = JsonDocument.Parse(await regular.Content.ReadAsStringAsync());
        Assert.Equal(session.RefreshToken, ordinary.RootElement.GetProperty("refresh_token").GetString());
        Assert.Equal(session.SessionExpiresAt, ordinary.RootElement.GetProperty("session_expires_at").GetDateTime());
        using var tooEarly = await Refresh(http, key, session.RefreshToken, true);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
        await ChangeSession(infra, session, "expires_at=clock_timestamp()+interval '60 days'");
        using var renewed = await Refresh(http, key, session.RefreshToken, true);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        using var json = JsonDocument.Parse(await renewed.Content.ReadAsStringAsync());
        var replacement = json.RootElement.GetProperty("refresh_token").GetString()!;
        Assert.NotEqual(session.RefreshToken, replacement);
        Assert.Equal(session.UserId, json.RootElement.GetProperty("user_id").GetGuid());
        Assert.Equal(session.SessionId, json.RootElement.GetProperty("session_id").GetGuid());
        Assert.InRange((json.RootElement.GetProperty("session_expires_at").GetDateTime() - DateTime.UtcNow).TotalDays, 179.99, 180.01);
        using var rejectedOld = await Refresh(http, key, session.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, rejectedOld.StatusCode);
        using var acceptedNew = await Refresh(http, key, replacement);
        Assert.Equal(HttpStatusCode.OK, acceptedNew.StatusCode);
        using var logout = await Send(http, HttpMethod.Post, "/auth/logout", session, key);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var revoked = await Refresh(http, key, replacement);
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
    }

    [PostgresFact]
    public async Task ConcurrentRenewalsHaveOneWinnerAndDoNotResurrectExpiredOrRevokedSessions()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true);
        using var http = app.GetTestClient();
        await ChangeSession(infra, session, "expires_at=clock_timestamp()+interval '60 days'");
        var proofs = Enumerable.Range(0, 8).Select(_ => key.Sign(Uri)).ToArray();
        var responses = await Task.WhenAll(proofs.Select(p => Refresh(http, key, session.RefreshToken, true, p)));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));
        using var json = JsonDocument.Parse(await responses.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("refresh_token").GetString()!;
        foreach (var response in responses) response.Dispose();
        foreach (var mutation in new[] { "revoked_at=clock_timestamp()", "expires_at=clock_timestamp()-interval '1 second'" })
        {
            await ChangeSession(infra, session, mutation);
            using var invalid = await Refresh(http, key, token, true);
            Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
            await ChangeSession(infra, session, "revoked_at=NULL, expires_at=clock_timestamp()+interval '60 days'");
        }
    }

    [PostgresFact]
    public async Task RenewalRequiresExistingVerifiedStateAndValidDpop()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        using var wrong = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true);
        using var http = app.GetTestClient();
        await ChangeSession(infra, session, "expires_at=clock_timestamp()+interval '60 days', is_verified=false, created_at=clock_timestamp()-interval '4 days'");
        using var denied = await Refresh(http, key, session.RefreshToken, true);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var ordinary = await Refresh(http, key, session.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, ordinary.StatusCode); // Existing age-based verification occurs only on ordinary refresh here.
        using var wrongKey = await Refresh(http, wrong, session.RefreshToken, true);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKey.StatusCode);
        var proof = key.Sign(Uri);
        using var valid = await Refresh(http, key, session.RefreshToken, true, proof);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        using var replay = await Refresh(http, key, session.RefreshToken, true, proof);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
    }
}
