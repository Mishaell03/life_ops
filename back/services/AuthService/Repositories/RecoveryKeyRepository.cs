using System.Security.Cryptography;
using Npgsql;
using Shared.Infrastructure.PostgreSQL.Sharding;
using AuthService.Security;
using Shared.Infrastructure.Errors;
using NpgsqlTypes;

namespace AuthService.Repositories;

public sealed class RecoveryKeyRepository(IShardRouter router)
{
    private const string ShardGroup = "identity";

    public Task<RecoveryKeyEntry> GetAuthorizedAsync(ProviderLinkSession identity, CancellationToken cancellationToken) =>
        router.ExecuteInTransactionAsync(ShardGroup, identity.UserId, async (connection, transaction, ct) =>
        {
            await SessionRepository.ReadCurrentAsync(connection, transaction, identity, false, ct);
            var result = await ReadAsync(connection, transaction, identity.UserId, ct);
            await EnsureNotExpiredAsync(connection, transaction, identity.UserId, identity.SessionId, ct);
            return result ?? throw new BackendException("NOT_FOUND");
        }, cancellationToken);

    public Task<bool> UpdateAuthorizedAsync(ProviderLinkSession identity, RecoveryKeyEntry entry, CancellationToken cancellationToken) =>
        router.ExecuteInTransactionAsync(ShardGroup, identity.UserId, async (connection, transaction, ct) =>
        {
            var session = await SessionRepository.ReadCurrentAsync(connection, transaction, identity, false, ct);
            if (!session.CanUpdateRecoveryKey) throw new BackendException("FORBIDDEN");
            await using var row = new NpgsqlCommand("SELECT 1 FROM user_recovery_keys WHERE user_id=@user FOR UPDATE", connection, transaction);
            row.Parameters.AddWithValue("user", identity.UserId);
            if (await row.ExecuteScalarAsync(ct) is null) throw new BackendException("NOT_FOUND");
            const string sql = """
                UPDATE user_recovery_keys SET salt=@salt, encrypted_master_key=@key, nonce=@nonce, tag=@tag
                WHERE user_id=@user AND EXISTS (
                    SELECT 1 FROM user_sessions WHERE user_id=@user AND id=@session AND expires_at > clock_timestamp()
                );
                """;
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("user", identity.UserId);
            command.Parameters.AddWithValue("session", identity.SessionId);
            command.Parameters.AddWithValue("salt", entry.Salt);
            command.Parameters.AddWithValue("key", entry.EncryptedMasterKey);
            command.Parameters.AddWithValue("nonce", entry.Nonce);
            command.Parameters.AddWithValue("tag", entry.Tag);
            if (await command.ExecuteNonQueryAsync(ct) != 1) throw new BackendException("UNAUTHORIZED");
            return true;
        }, cancellationToken);

    // Read the encrypted recovery key
    public async Task<RecoveryKeyEntry?> FindAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await router.ExecuteInTransactionAsync<RecoveryKeyEntry?>(
            ShardGroup,
            userId,
            async (connection, transaction, ct) =>
                await ReadAsync(connection, transaction, userId, ct),
            cancellationToken);
    }

    // Create a recovery key without overwriting an existing one
    public async Task<RecoveryKeyCreateResult> CreateAsync(
        Guid userId,
        Guid sessionId,
        RecoveryKeyEntry entry,
        CancellationToken cancellationToken = default,
        byte[]? expectedThumbprint = null)
    {
        return await router.ExecuteInTransactionAsync<RecoveryKeyCreateResult>(
            ShardGroup,
            userId,
            async (connection, transaction, ct) =>
            {
                const string userSql = """
                                       SELECT is_blocked
                                       FROM users
                                       WHERE user_id = @user_id
                                       FOR SHARE;
                                       """;

                await using var userCommand = new NpgsqlCommand(
                    userSql,
                    connection,
                    transaction);

                userCommand.Parameters.AddWithValue("user_id", userId);

                if (await userCommand.ExecuteScalarAsync(ct) is not false)
                {
                    return RecoveryKeyCreateResult.InvalidSession;
                }

                const string sessionSql = """
                                          SELECT 1
                                          FROM user_sessions
                                          WHERE id = @session_id
                                            AND user_id = @user_id
                                            AND revoked_at IS NULL
                                            AND expires_at > clock_timestamp()
                                            AND (@jkt IS NULL OR auth_key_thumbprint=@jkt)
                                          FOR SHARE;
                                          """;

                await using var sessionCommand = new NpgsqlCommand(sessionSql, connection, transaction);
                sessionCommand.Parameters.AddWithValue("session_id", sessionId);
                sessionCommand.Parameters.AddWithValue("user_id", userId);
                sessionCommand.Parameters.Add("jkt", NpgsqlDbType.Bytea).Value = (object?)expectedThumbprint ?? DBNull.Value;

                if (await sessionCommand.ExecuteScalarAsync(ct) is null)
                {
                    return RecoveryKeyCreateResult.InvalidSession;
                }

                const string sql = """
                                   INSERT INTO user_recovery_keys (
                                       user_id,
                                       salt,
                                       encrypted_master_key,
                                       nonce,
                                       tag
                                   )
                                   VALUES (
                                       @user_id,
                                       @salt,
                                       @encrypted_master_key,
                                       @nonce,
                                       @tag
                                   )
                                   ON CONFLICT (user_id) DO NOTHING;
                                   """;

                await using var command = new NpgsqlCommand(
                    sql,
                    connection,
                    transaction);

                command.Parameters.AddWithValue("user_id", userId);
                command.Parameters.AddWithValue("salt", entry.Salt);
                command.Parameters.AddWithValue("encrypted_master_key", entry.EncryptedMasterKey);
                command.Parameters.AddWithValue("nonce", entry.Nonce);
                command.Parameters.AddWithValue("tag", entry.Tag);

                var inserted = await command.ExecuteNonQueryAsync(ct);
                // INSERT may wait on an uncommitted unique conflict even though our session row is locked.
                // Throw (rather than return InvalidSession) so a late insertion is rolled back by the router.
                await EnsureNotExpiredAsync(connection, transaction, userId, sessionId, ct);
                if (inserted == 1)
                {
                    return RecoveryKeyCreateResult.Success;
                }

                // Allow retries with the exact same payload
                var existing = await ReadAsync(connection, transaction, userId, ct);
                await EnsureNotExpiredAsync(connection, transaction, userId, sessionId, ct);

                if (existing is not null && Matches(existing, entry))
                {
                    return RecoveryKeyCreateResult.Success;
                }

                return RecoveryKeyCreateResult.AlreadyExists;
            },
            cancellationToken);
    }

    private static async Task EnsureNotExpiredAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid sessionId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            SELECT 1 FROM user_sessions WHERE user_id=@user AND id=@session AND expires_at > clock_timestamp()
            """, connection, transaction);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("session", sessionId);
        if (await command.ExecuteScalarAsync(ct) is null) throw new BackendException("UNAUTHORIZED");
    }

    private static async Task<RecoveryKeyEntry?> ReadAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid userId,
        CancellationToken cancellationToken)
    {
        const string sql = """
                           SELECT
                               salt,
                               encrypted_master_key,
                               nonce,
                               tag
                           FROM user_recovery_keys
                           WHERE user_id = @user_id;
                           """;

        await using var command = new NpgsqlCommand(
            sql,
            connection,
            transaction);

        command.Parameters.AddWithValue("user_id", userId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new RecoveryKeyEntry(
            reader.GetFieldValue<byte[]>(0),
            reader.GetFieldValue<byte[]>(1),
            reader.GetFieldValue<byte[]>(2),
            reader.GetFieldValue<byte[]>(3));
    }

    private static bool Matches(
        RecoveryKeyEntry existing,
        RecoveryKeyEntry incoming)
    {
        return CryptographicOperations.FixedTimeEquals(existing.Salt, incoming.Salt)
               && CryptographicOperations.FixedTimeEquals(existing.EncryptedMasterKey, incoming.EncryptedMasterKey)
               && CryptographicOperations.FixedTimeEquals(existing.Nonce, incoming.Nonce)
               && CryptographicOperations.FixedTimeEquals(existing.Tag, incoming.Tag);
    }
}
