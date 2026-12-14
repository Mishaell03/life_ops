using System.Security.Cryptography;
using AuthService.Repositories;
using Npgsql;
using Shared.Infrastructure.Errors;
using static AuthService.Tests.AuthenticationTests;
using static AuthService.Tests.MigrationClient;

namespace AuthService.Tests;

public sealed class RecoveryExpiryTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    [PostgresFact]
    public async Task ReplacementCannotWriteAfterRecoveryRowLockWaitExpiry()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        var session = await Login(context, key);
        var original = RecoveryMigrationTests.Payload();
        await context.Service.CreateRecoveryKeyAsync(session.UserId, session.SessionId, original);
        await ChangeSession(infra, session, "created_at=clock_timestamp()-interval '4 days', is_verified=true, expires_at=clock_timestamp()+interval '1 second'");
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = infra.Router.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
        {
            await using var command = new NpgsqlCommand("SELECT 1 FROM user_recovery_keys WHERE user_id=@user FOR UPDATE", connection, tx);
            command.Parameters.AddWithValue("user", session.UserId);
            await command.ExecuteScalarAsync(ct);
            ready.SetResult();
            await release.Task;
            return true;
        });
        await ready.Task;
        var update = context.Service.UpdateRecoveryKeyAsync(new(session.UserId, session.SessionId, key.Thumbprint), RecoveryMigrationTests.Payload(), default);
        try { await Task.Delay(1300); Assert.False(update.IsCompleted); }
        finally { release.SetResult(); await blocker; }
        Assert.Equal("UNAUTHORIZED", (await Assert.ThrowsAsync<BackendException>(() => update)).Code);
        Assert.Equal(original.EncryptedMasterKey, (await new RecoveryKeyRepository(infra.Router).FindAsync(session.UserId))!.EncryptedMasterKey);
    }

    [PostgresFact]
    public async Task InitialInsertCannotCommitAfterSessionLockWaitExpiry()
    {
        using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
        using var key = new ProofKey();
        var session = await Login(context, key);
        await ChangeSession(infra, session, "expires_at=clock_timestamp()+interval '1 second'");
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = infra.Router.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
        {
            await using var command = new NpgsqlCommand("SELECT 1 FROM user_sessions WHERE user_id=@user AND id=@session FOR UPDATE", connection, tx);
            command.Parameters.AddWithValue("user", session.UserId);
            command.Parameters.AddWithValue("session", session.SessionId);
            await command.ExecuteScalarAsync(ct);
            ready.SetResult();
            await release.Task;
            return true;
        });
        await ready.Task;
        var creation = context.Service.CreateRecoveryKeyAsync(session.UserId, session.SessionId, RecoveryMigrationTests.Payload());
        try { await Task.Delay(1300); Assert.False(creation.IsCompleted); }
        finally { release.SetResult(); await blocker; }
        var error = await Assert.ThrowsAsync<BackendException>(() => creation);
        Assert.Equal("UNAUTHORIZED", error.Code);
        Assert.Null(await new RecoveryKeyRepository(infra.Router).FindAsync(session.UserId));
    }

    [PostgresFact]
    public async Task UniqueConflictWaitRechecksExpiryForBothCommitAndRollback()
    {
        foreach (var commit in new[] { true, false })
        {
            using var context = new Context(infra, RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString());
            using var key = new ProofKey();
            var session = await Login(context, key);
            var payload = RecoveryMigrationTests.Payload();
            await ChangeSession(infra, session, "expires_at=clock_timestamp()+interval '1 second'");
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var blocker = infra.Router.ExecuteInTransactionAsync("identity", session.UserId, async (connection, tx, ct) =>
            {
                await using var command = new NpgsqlCommand("INSERT INTO user_recovery_keys(user_id,salt,encrypted_master_key,nonce,tag) VALUES (@user,@salt,@key,@nonce,@tag)", connection, tx);
                command.Parameters.AddWithValue("user", session.UserId);
                command.Parameters.AddWithValue("salt", payload.Salt);
                command.Parameters.AddWithValue("key", payload.EncryptedMasterKey);
                command.Parameters.AddWithValue("nonce", payload.Nonce);
                command.Parameters.AddWithValue("tag", payload.Tag);
                await command.ExecuteNonQueryAsync(ct);
                ready.SetResult();
                await release.Task;
                if (!commit) throw new InvalidOperationException("Test rollback");
                return true;
            });
            await ready.Task;
            var creation = context.Service.CreateRecoveryKeyAsync(session.UserId, session.SessionId, payload);
            try { await Task.Delay(1300); Assert.False(creation.IsCompleted); }
            finally
            {
                release.SetResult();
                try { await blocker; } catch (InvalidOperationException) when (!commit) { }
            }
            Assert.Equal("UNAUTHORIZED", (await Assert.ThrowsAsync<BackendException>(() => creation)).Code);
            var stored = await new RecoveryKeyRepository(infra.Router).FindAsync(session.UserId);
            if (commit) Assert.Equal(payload.EncryptedMasterKey, stored!.EncryptedMasterKey);
            else Assert.Null(stored); // The late successful INSERT must have been rolled back, not committed with InvalidSession.
        }
    }
}
