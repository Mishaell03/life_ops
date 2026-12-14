using System.Net.Http.Json;
using AuthService.Models.Auth;
using Npgsql;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.YandexVerificationTests;

namespace AuthService.Tests;

internal static class MigrationClient
{
    public static async Task<VerifyResponse> Login(Context context, ProofKey key)
    {
        const string uri = "https://localhost/auth/yandex";
        var device = Guid.NewGuid();
        var state = State(await context.Service.YandexAsync(new(device, Redirect, "en"), key.Sign(uri), uri));
        return await context.Service.YandexCallbackAsync(new(device, state, "code"), key.Sign(uri + "/callback"), uri + "/callback", null)
            ?? throw new InvalidOperationException("Expected login response.");
    }

    public static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path,
        VerifyResponse session, ProofKey key, object? body = null, string? proof = null)
    {
        var uri = "https://localhost" + path;
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.TryAddWithoutValidation("Authorization", "DPoP " + session.AccessToken);
        request.Headers.TryAddWithoutValidation("DPoP", proof ?? key.Sign(uri, method.Method, session.AccessToken));
        return await client.SendAsync(request);
    }

    public static Task<int> ChangeSession(AuthInfrastructure infra, VerifyResponse session, string assignments) =>
        infra.Router.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand($"UPDATE user_sessions SET {assignments} WHERE user_id=@user AND id=@session", connection, tx);
            cmd.Parameters.AddWithValue("user", session.UserId);
            cmd.Parameters.AddWithValue("session", session.SessionId);
            return await cmd.ExecuteNonQueryAsync(ct);
        });
}
