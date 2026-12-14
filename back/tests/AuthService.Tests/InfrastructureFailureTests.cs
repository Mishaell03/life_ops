using System.Security.Cryptography;
using Npgsql;
using Shared.Infrastructure.Errors;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.PostgreSQL.Sharding;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;

namespace AuthService.Tests;

public sealed class InfrastructureFailureTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    [PostgresFact]
    public async Task DevelopmentSmsStartVerifyAndCancellationKeepExistingContract()
    {
        using var context = new Context(infra, "unused", sms: true);
        using var key = new ProofKey();
        const string start = "https://localhost/auth/start", verify = "https://localhost/auth/verify";
        const string phone = "+12025550123";
        var device = Guid.NewGuid().ToString();
        var challenge = await context.Service.StartAsync(new(phone, device), key.Sign(start), start);
        var response = await context.Service.VerifyAsync(new(challenge.ChallengeId, phone, device, "0000", "en"),
            key.Sign(verify), verify, null);
        Assert.NotEmpty(response.AccessToken);
        Assert.NotEmpty(response.RefreshToken);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Service.StartAsync(new(phone, device),
            key.Sign(start), start, cancellation.Token));
    }

    [PostgresFact]
    public async Task LoginNormalizesOnlyTemporaryFailuresAndNeverRetriesBusinessWork()
    {
        foreach (var error in new Exception[] { new NpgsqlException("Lost connection", new IOException()),
                     new PostgresException("Shutdown", "FATAL", "FATAL", "57P01"),
                     new ShardRoutingException("Frozen"), new TimeoutException(), new OperationCanceledException() })
        {
            var router = new FailedRouter(error);
            using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(), router: router);
            using var key = new ProofKey();
            Assert.Equal("SERVICE_UNAVAILABLE", (await Assert.ThrowsAsync<BackendException>(() => Login(context, key))).Code);
            Assert.Equal(1, router.Calls);
            Assert.True(router.Token.CanBeCanceled);
        }
        foreach (var error in new Exception[] { new PostgresException("Denied", "ERROR", "ERROR", "42501"),
                     new PostgresException("Constraint", "ERROR", "ERROR", "23505"), new InvalidOperationException("Bug"),
                     new BackendException("FORBIDDEN") })
        {
            var router = new FailedRouter(error);
            using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(), router: router);
            using var key = new ProofKey();
            var actual = await Record.ExceptionAsync(() => Login(context, key));
            Assert.Same(error, actual);
            Assert.Equal(1, router.Calls);
        }
    }

    [PostgresFact]
    public async Task CallerCancellationIsNotConvertedToServiceUnavailable()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        const string uri = "https://localhost/auth/yandex";
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Service.YandexAsync(
            new(Guid.NewGuid(), YandexVerificationTests.Redirect, "en"), key.Sign(uri), uri, cancellation.Token));
    }

    private sealed class FailedRouter(Exception error) : IShardRouter
    {
        public int Calls;
        public CancellationToken Token;
        public ShardRoute Resolve(string groupName, Guid entityId) => throw new NotSupportedException();
        public Task<T> ExecuteInTransactionAsync<T>(string groupName, Guid entityId,
            Func<NpgsqlConnection, NpgsqlTransaction, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
        { Calls++; Token = cancellationToken; return Task.FromException<T>(error); }
    }
}
