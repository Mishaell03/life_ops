using System.Security.Cryptography;
using AuthService.Models.Auth;
using AuthService.Repositories;
using AuthService.Services;
using Npgsql;
using Shared.Infrastructure.Errors;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Logging.Models;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;

namespace AuthService.Tests;

public sealed class RestrictedRoleTests
{
    [PostgresFact]
    public async Task ExistingPermissionsSupportRepositoriesWithoutOwnerOrExtraGrants()
    {
        var infra = new AuthInfrastructure(restricted: true);
        try
        {
            await infra.InitializeAsync();
            foreach (var source in new[] { infra.Directory, infra.Shards[0], infra.Platform, infra.Events })
            {
                await using var connection = await source.OpenPrimaryConnectionAsync();
                await using var command = new NpgsqlCommand("SELECT current_user, rolsuper, rolcreatedb, rolcreaterole, rolbypassrls FROM pg_roles WHERE rolname=current_user", connection);
                await using var reader = await command.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("lifeops_auth", reader.GetString(0));
                for (var n = 1; n <= 4; n++) Assert.False(reader.GetBoolean(n));
            }
            using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
            using var key = new ProofKey();
            var session = await Login(context, key); // Directory/provider insert/activation, fenced user/session creation.
            var second = await Login(context, key); // Existing directory/provider/user reads and second session.
            Assert.Equal(session.UserId, second.UserId);
            var directory = new UserDirectoryRepository(infra.Directory, new AuthService.Security.PhoneSecurity(context.Config));
            await directory.LinkProviderAsync(session.UserId, "tg", "123456789", DateTime.UtcNow.AddMinutes(1), default);
            Assert.Equal(session.UserId, (await directory.GetOrCreateProviderPendingAsync("tg", "123456789")).UserId);
            var identity = new AuthService.Security.ProviderLinkSession(session.UserId, session.SessionId, key.Thumbprint);
            var payload = RecoveryMigrationTests.Payload();
            await context.Service.CreateRecoveryKeyAsync(session.UserId, session.SessionId, payload, expectedThumbprint: key.Thumbprint);
            Assert.Equal(payload.EncryptedMasterKey, (await context.Service.GetRecoveryKeyAsync(identity, default)).EncryptedMasterKey);
            await infra.OwnerRouter.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
            {
                await using var command = new NpgsqlCommand("UPDATE user_sessions SET created_at=clock_timestamp()-interval '4 days', is_verified=true, expires_at=clock_timestamp()+interval '60 days' WHERE user_id=@user AND id=@session", connection, tx);
                command.Parameters.AddWithValue("user", session.UserId);
                command.Parameters.AddWithValue("session", session.SessionId);
                return await command.ExecuteNonQueryAsync(ct);
            });
            await context.Service.UpdateRecoveryKeyAsync(identity, RecoveryMigrationTests.Payload(), default);
            var lifecycle = new SessionLifecycleService(new SessionRepository(infra.Router, context.Config), new AppVersionRepository(infra.Platform));
            Assert.True((await lifecycle.InitializeDeviceAsync(identity, new("0.1.0", "Device_1", "linux"), default)).Success);
            Assert.True((await lifecycle.BootstrapAsync(identity, new("0.1.0", "Device_1"), default)).IsSessionNeedUpdate);
            const string uri = "https://localhost/auth/refresh";
            await context.Service.RefreshAsync(new(session.RefreshToken), key.Sign(uri), uri);
            await context.Service.RefreshAsync(new(session.RefreshToken, true), key.Sign(uri), uri);
            await context.Service.LogoutAsync(session.UserId, session.SessionId);
            using var sms = new Context(infra, "unused", sms: true);
            const string start = "https://localhost/auth/start", verify = "https://localhost/auth/verify";
            var device = Guid.NewGuid().ToString();
            var challenge = await sms.Service.StartAsync(new("+12025550123", device), key.Sign(start), start);
            Assert.NotEmpty((await sms.Service.VerifyAsync(new(challenge.ChallengeId, "+12025550123", device, "0000", "en"), key.Sign(verify), verify, null)).AccessToken);
            Assert.NotNull(await new ErrorCatalog(infra.Platform).GetAsync("NOT_FOUND", "en", default));
            var logger = new EventLogger(infra.Events, "AuthService.Tests", "test");
            await logger.LogUserEventAsync(new UserEvent { Event = "ROLE_VERIFIED", RequestMethod = "POST", RequestPath = "/auth/recovery", UserId = session.UserId, HttpStatusCode = 200 });
            await logger.LogServerErrorAsync(new ServerError { ErrorCode = "INTERNAL_ERROR", Message = "Synthetic role verification", Severity = "error" });
            await using var restricted = await infra.Shards[0].OpenPrimaryConnectionAsync();
            var denied = await Assert.ThrowsAsync<PostgresException>(() => new NpgsqlCommand("SELECT * FROM bucket_ownership", restricted).ExecuteNonQueryAsync());
            Assert.Equal("42501", denied.SqlState); // Ownership is asserted via the existing security-definer function, not a grant.
        }
        finally { await infra.DisposeAsync(); }
    }
}
