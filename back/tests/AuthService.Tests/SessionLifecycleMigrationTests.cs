using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using AuthService.Models.Auth;
using Microsoft.AspNetCore.TestHost;
using Npgsql;
using Shared.Infrastructure.PostgreSQL;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;

namespace AuthService.Tests;

public sealed class SessionLifecycleMigrationTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    private static Context Context(AuthInfrastructure infra) => new(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());

    [PostgresFact]
    public async Task InitializeBootstrapAndReleaseNotesPreserveLegacySemanticsWithSeededDottedVersions()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var session = await Login(context, key);
        var connections = new RecordingConnections(infra.Platform);
        await using var app = await QrPipeline.StartAsync(infra, context, platform: connections, productionErrors: true);
        using var http = app.GetTestClient();
        using var missing = await Send(http, HttpMethod.Post, "/session/bootstrap", session, key, new SessionBootstrapRequest("0.1.0", "Device_1"));
        Assert.Equal(HttpStatusCode.Conflict, missing.StatusCode);
        using var initialize = await Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("0.1.0", "Device_1", "linux"));
        Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
        var beforeDuplicate = connections.PrimaryReads;
        using var duplicate = await Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("0.1.0", "Other", "linux"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(beforeDuplicate + 1, connections.PrimaryReads); // Catalog lookup only; no repeated version read.
        using var bootstrap = await Send(http, HttpMethod.Post, "/session/bootstrap", session, key, new SessionBootstrapRequest("0.1.0", "Device_1"));
        var unchanged = (await bootstrap.Content.ReadFromJsonAsync<SessionBootstrapResponse>())!;
        Assert.False(unchanged.IsSessionNeedUpdate);
        Assert.False(unchanged.IsUpdated);
        Assert.Null(unchanged.ReleaseNotes);
        await AuthInfrastructure.Execute(infra.Platform, "INSERT INTO app_versions(platform,app_version,backend_version,user_release_notes) VALUES ('linux','0.2.0','1.0.0','New features');");
        await ChangeSession(infra, session, "expires_at=clock_timestamp()+interval '60 days'");
        using var updated = await Send(http, HttpMethod.Post, "/session/bootstrap", session, key, new SessionBootstrapRequest("0.2.0", "Device_1"));
        var changed = (await updated.Content.ReadFromJsonAsync<SessionBootstrapResponse>())!;
        Assert.True(changed.IsSessionNeedUpdate);
        Assert.True(changed.IsUpdated);
        Assert.Equal("New features", changed.ReleaseNotes);
        var current = await new AuthService.Repositories.SessionRepository(infra.Router, context.Config)
            .ReadCurrentAsync(new(session.UserId, session.SessionId, key.Thumbprint), CancellationToken.None);
        Assert.Equal("0.1.0", current.AppVersion); // Python bootstrap did not rewrite initialized metadata.
        Assert.Equal("Device_1", current.DeviceName);
        Assert.Equal(0, connections.ReplicaReads);
        Assert.True(connections.PrimaryReads > 0);
    }

    [PostgresFact]
    public async Task UnsupportedUnknownInvalidAndConcurrentDeviceInitializationAreHandled()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true);
        using var http = app.GetTestClient();
        using var unknown = await Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("missing", "Device_1", "web"));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        await AuthInfrastructure.Execute(infra.Platform, "INSERT INTO app_versions(platform,app_version,backend_version,is_force_update) VALUES ('web','obsolete','1.0.0',TRUE);");
        using var unsupported = await Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("obsolete", "Device_1", "web"));
        Assert.Equal(HttpStatusCode.Forbidden, unsupported.StatusCode);
        using var invalid = await Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("0.1.0", "bad name", "web"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var proof1 = key.Sign("https://localhost/session/device", accessToken: session.AccessToken);
        var proof2 = key.Sign("https://localhost/session/device", accessToken: session.AccessToken);
        var responses = await Task.WhenAll(
            Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("0.1.0", "Device_1", "web"), proof1),
            Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("0.1.0", "Device_2", "web"), proof2));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in responses) response.Dispose();
        using var forcedBootstrap = await Send(http, HttpMethod.Post, "/session/bootstrap", session, key, new SessionBootstrapRequest("obsolete", "Device_1"));
        Assert.Equal(HttpStatusCode.Forbidden, forcedBootstrap.StatusCode);
    }

    [PostgresFact]
    public async Task BootstrapRejectsExpiredRevokedBlockedAndInvalidProofSessions()
    {
        using var context = Context(infra);
        using var key = new ProofKey();
        using var wrong = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true);
        using var http = app.GetTestClient();
        using var initialize = await Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("0.1.0", "Device_1", "ios"));
        Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
        using var invalid = await Send(http, HttpMethod.Post, "/session/bootstrap", session, wrong, new SessionBootstrapRequest("0.1.0", "Device_1"));
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        foreach (var mutation in new[] { "expires_at=clock_timestamp()-interval '1 second'", "revoked_at=clock_timestamp()" })
        {
            await ChangeSession(infra, session, mutation);
            using var rejected = await Send(http, HttpMethod.Post, "/session/bootstrap", session, key, new SessionBootstrapRequest("0.1.0", "Device_1"));
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
            await ChangeSession(infra, session, "revoked_at=NULL, expires_at=clock_timestamp()+interval '180 days'");
        }
        await infra.Router.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("UPDATE users SET is_blocked=true WHERE user_id=@user", connection, tx);
            cmd.Parameters.AddWithValue("user", session.UserId);
            return await cmd.ExecuteNonQueryAsync(ct);
        });
        using var blocked = await Send(http, HttpMethod.Post, "/session/bootstrap", session, key, new SessionBootstrapRequest("0.1.0", "Device_1"));
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
    }

    internal sealed class RecordingConnections(IPostgresConnectionProvider inner) : IPostgresConnectionProvider
    {
        public int PrimaryReads;
        public int ReplicaReads;
        public ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(CancellationToken cancellationToken = default)
        { Interlocked.Increment(ref PrimaryReads); return inner.OpenPrimaryConnectionAsync(cancellationToken); }
        public ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(CancellationToken cancellationToken = default)
        { Interlocked.Increment(ref ReplicaReads); throw new InvalidOperationException("Unsafe replica read in authorization path."); }
    }
}
