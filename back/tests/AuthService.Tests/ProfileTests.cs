using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using AuthService.Models.Auth;
using AuthService.Security;
using Microsoft.AspNetCore.TestHost;
using Npgsql;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;

namespace AuthService.Tests;

public sealed class ProfileTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    private static Context Context(AuthInfrastructure infra) =>
        new(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("user@example.com")]
    public void ProfileOmitsEmailOnlyWhenMissing(string? email)
    {
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(new ProfileResponse(null, null, email)));
        Assert.True(json.RootElement.TryGetProperty("name", out _));
        Assert.True(json.RootElement.TryGetProperty("phone", out _));
        Assert.Equal(email is not null, json.RootElement.TryGetProperty("email", out var value));
        if (email is not null) Assert.Equal(email, value.GetString());
    }

    [PostgresFact]
    public async Task ProfileReturnsStoredNameAndDecryptedPhoneAndNullableMissingFields()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var http = app.GetTestClient();
        using var empty = await Send(http, HttpMethod.Get, "/auth/profile", session, key);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Equal(new ProfileResponse(null, null, null), await empty.Content.ReadFromJsonAsync<ProfileResponse>());

        const string name = "Иванов Иван Иванович";
        const string phone = "+79991234567";
        var encrypted = new PhoneSecurity(context.Config).Encrypt(session.UserId, phone);
        await infra.Router.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("UPDATE users SET name=@name, phone_enc=@phone WHERE user_id=@user", connection, tx);
            cmd.Parameters.AddWithValue("name", name);
            cmd.Parameters.AddWithValue("phone", encrypted);
            cmd.Parameters.AddWithValue("user", session.UserId);
            return await cmd.ExecuteNonQueryAsync(ct);
        });
        // Client-supplied user IDs cannot select somebody else's profile.
        using var populated = await Send(http, HttpMethod.Get, "/auth/profile?user_id=" + Guid.NewGuid(), session, key,
            proof: key.Sign("https://localhost/auth/profile", "GET", session.AccessToken));
        Assert.Equal(HttpStatusCode.OK, populated.StatusCode);
        Assert.Equal(new ProfileResponse(name, phone, null), await populated.Content.ReadFromJsonAsync<ProfileResponse>());
        Assert.Contains("no-store", populated.Headers.CacheControl!.ToString());
    }

    [PostgresFact]
    public async Task ProfileRejectsAnonymousWrongKeyExpiredRevokedAndBlockedSessions()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        using var wrong = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var http = app.GetTestClient();
        using var anonymous = await http.GetAsync("/auth/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var invalid = await Send(http, HttpMethod.Get, "/auth/profile", session, wrong);
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        foreach (var mutation in new[] { "expires_at=clock_timestamp()-interval '1 second'", "revoked_at=clock_timestamp()" })
        {
            await ChangeSession(infra, session, mutation);
            using var rejected = await Send(http, HttpMethod.Get, "/auth/profile", session, key);
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
            await ChangeSession(infra, session, "revoked_at=NULL, expires_at=clock_timestamp()+interval '180 days'");
        }
        await infra.Router.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("UPDATE users SET is_blocked=true WHERE user_id=@user", connection, tx);
            cmd.Parameters.AddWithValue("user", session.UserId);
            return await cmd.ExecuteNonQueryAsync(ct);
        });
        using var blocked = await Send(http, HttpMethod.Get, "/auth/profile", session, key);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
    }

    [PostgresFact]
    public async Task ExistingLogoutRevokesOnlyCurrentSessionAndPreventsProfileReadsAndRefresh()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var session = await Login(context, key);
        var other = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context);
        using var http = app.GetTestClient();
        using var logout = await Send(http, HttpMethod.Post, "/auth/logout", session, key);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var profile = await Send(http, HttpMethod.Get, "/auth/profile", session, key);
        Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);
        using var active = await Send(http, HttpMethod.Get, "/auth/profile", other, key);
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        const string uri = "https://localhost/auth/refresh";
        using var refresh = new HttpRequestMessage(HttpMethod.Post, uri)
        { Content = JsonContent.Create(new RefreshRequest(session.RefreshToken)) };
        refresh.Headers.TryAddWithoutValidation("DPoP", key.Sign(uri));
        using var rejected = await http.SendAsync(refresh);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var body = await rejected.Content.ReadAsStringAsync();
        Assert.Contains("AUTH_INVALID_REFRESH_TOKEN", body);
    }
}
