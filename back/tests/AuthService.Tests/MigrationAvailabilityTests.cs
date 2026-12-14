using System.Net;
using System.Security.Cryptography;
using AuthService.Models.Auth;
using AuthService.Repositories;
using Microsoft.AspNetCore.TestHost;
using Npgsql;
using Shared.Infrastructure.PostgreSQL;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;

namespace AuthService.Tests;

public sealed class MigrationAvailabilityTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    [PostgresFact]
    public async Task FrozenBucketRejectsMigratedReadsAndWritesIncludingLogoutAndRenewal()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        var session = await Login(context, key);
        await using var app = await QrPipeline.StartAsync(infra, context, productionErrors: true);
        using var http = app.GetTestClient();
        using var created = await Send(http, HttpMethod.Post, "/auth/recovery", session, key, RecoveryMigrationTests.Payload());
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var route = infra.Router.Resolve("identity", session.UserId);
        var shard = infra.Shards[route.ConnectionKey == "a" ? 0 : 1];
        await AuthInfrastructure.Execute(shard, $"UPDATE bucket_ownership SET status='frozen' WHERE bucket_id={route.BucketId}");
        try
        {
            foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
            {
                (HttpMethod.Get, "/auth/recovery", null),
                (HttpMethod.Post, "/auth/recovery", RecoveryMigrationTests.Payload()),
                (HttpMethod.Put, "/auth/recovery", RecoveryMigrationTests.Payload()),
                (HttpMethod.Post, "/session/device", new DeviceInfoRequest("0.1.0", "Device_1", "linux")),
                (HttpMethod.Post, "/session/bootstrap", new SessionBootstrapRequest("0.1.0", "Device_1")),
                (HttpMethod.Post, "/auth/logout", null)
            })
            {
                using var failed = await Send(http, method, path, session, key, body);
                Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
            }
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://localhost/auth/refresh")
            { Content = System.Net.Http.Json.JsonContent.Create(new RefreshRequest(session.RefreshToken, true)) };
            request.Headers.TryAddWithoutValidation("DPoP", key.Sign("https://localhost/auth/refresh"));
            using var renewal = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, renewal.StatusCode);
        }
        finally { await AuthInfrastructure.Execute(shard, $"UPDATE bucket_ownership SET status='active' WHERE bucket_id={route.BucketId}"); }
    }

    [PostgresFact]
    public async Task FailedPlatformAndErrorCatalogDoNotFallBackToReplicaOrChangeOutageToSuccess()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        var session = await Login(context, key);
        var unavailable = new FailedPrimary();
        await using var app = await QrPipeline.StartAsync(infra, context, platform: unavailable, productionErrors: true);
        using var http = app.GetTestClient();
        using var response = await Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("0.1.0", "Device_1", "web"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("SERVICE_UNAVAILABLE", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, unavailable.ReplicaReads);
    }

    [PostgresFact]
    public async Task RedisReplayOutageRejectsMigratedOperationBeforeDatabaseMutation()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        var session = await Login(context, key);
        var own = new AuthInfrastructure();
        try
        {
            await own.InitializeAsync();
            await using var otherRedis = await own.ConnectRedisAsync();
            await using var app = await QrPipeline.StartAsync(infra, context, otherRedis, productionErrors: true);
            using var http = app.GetTestClient();
            await own.DisposeAsync(); // Test-owned process only; no existing infrastructure.
            using var response = await Send(http, HttpMethod.Post, "/session/device", session, key, new DeviceInfoRequest("0.1.0", "Device_1", "web"));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var stored = await new SessionRepository(infra.Router, context.Config)
                .ReadCurrentAsync(new(session.UserId, session.SessionId, key.Thumbprint), CancellationToken.None);
            Assert.Null(stored.Platform);
        }
        finally { await own.DisposeAsync(); }
    }

    private sealed class FailedPrimary : IPostgresConnectionProvider
    {
        public int ReplicaReads;
        public ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromException<NpgsqlConnection>(new NpgsqlException("Synthetic unavailable primary", new IOException("Connection lost")));
        public ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(CancellationToken cancellationToken = default)
        { Interlocked.Increment(ref ReplicaReads); throw new InvalidOperationException("Unsafe replica fallback"); }
    }
}
