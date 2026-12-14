using System.Buffers.Binary;
using System.Data;
using AuthService.Security;
using Shared.Infrastructure.Errors;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Infrastructure.PostgreSQL;

namespace AuthService.Repositories;

public sealed class UserDirectoryRepository
{
    private readonly IPostgresConnectionProvider _postgres;
    private readonly PhoneSecurity _phoneSecurity;

    public UserDirectoryRepository(
        [FromKeyedServices("identity_directory_db")]
        IPostgresConnectionProvider postgres,
        PhoneSecurity phoneSecurity)
    {
        _postgres = postgres;
        _phoneSecurity = phoneSecurity;
    }

    // Find an existing user by phone number
    public async Task<UserDirectoryEntry?> FindByPhoneAsync(
        string phone,
        CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNormalizer.Normalize(phone);
        var hash = _phoneSecurity.Hash(normalized);

        await using var connection = await _postgres.OpenPrimaryConnectionAsync(cancellationToken);

        return await FindMatchingAsync(
            connection,
            null,
            normalized,
            hash,
            cancellationToken);
    }

    // Return an existing user or create a pending directory entry.
    // Must only be called after successful phone verification.
    public async Task<UserDirectoryEntry> GetOrCreatePendingAsync(
        string phone,
        CancellationToken cancellationToken = default)
    {
        var normalized = PhoneNormalizer.Normalize(phone);
        var hash = _phoneSecurity.Hash(normalized);

        await using var connection = await _postgres.OpenPrimaryConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        await LockPhoneAsync(
            connection,
            transaction,
            hash,
            cancellationToken);

        var existing = await FindMatchingAsync(
            connection,
            transaction,
            normalized,
            hash,
            cancellationToken);

        if (existing is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return existing;
        }

        var userId = Guid.CreateVersion7();

        var encryptedPhone = _phoneSecurity.Encrypt(
            userId,
            normalized);

        const string sql = """
                           INSERT INTO user_directory (
                               user_id,
                               phone_hash,
                               phone_enc,
                               status
                           )
                           VALUES (
                               @user_id,
                               @phone_hash,
                               @phone_enc,
                               'pending'
                           )
                           RETURNING public_id;
                           """;

        await using var command = new NpgsqlCommand(
            sql,
            connection,
            transaction);

        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("phone_hash", hash);
        command.Parameters.AddWithValue("phone_enc", encryptedPhone);

        var result = await command.ExecuteScalarAsync(cancellationToken);

        if (result is not long publicId)
        {
            throw new InvalidOperationException("Failed to create user directory entry.");
        }

        await transaction.CommitAsync(cancellationToken);

        return new UserDirectoryEntry(
            userId,
            publicId,
            "pending");
    }

    // Activate a directory entry after successful shard creation
    public async Task<bool> ActivateAsync(
        Guid userId,
        long publicId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _postgres.OpenPrimaryConnectionAsync(cancellationToken);

        const string updateSql = """
                                 UPDATE user_directory
                                 SET
                                     status = 'active',
                                     updated_at = NOW()
                                 WHERE user_id = @user_id
                                   AND public_id = @public_id
                                   AND status = 'pending';
                                 """;

        await using var updateCommand = new NpgsqlCommand(
            updateSql,
            connection);

        updateCommand.Parameters.AddWithValue("user_id", userId);
        updateCommand.Parameters.AddWithValue("public_id", publicId);

        var affectedRows = await updateCommand.ExecuteNonQueryAsync(cancellationToken);

        if (affectedRows == 1)
        {
            return true;
        }

        const string selectSql = """
                                 SELECT status
                                 FROM user_directory
                                 WHERE user_id = @user_id
                                   AND public_id = @public_id;
                                 """;

        await using var selectCommand = new NpgsqlCommand(
            selectSql,
            connection);

        selectCommand.Parameters.AddWithValue("user_id", userId);
        selectCommand.Parameters.AddWithValue("public_id", publicId);

        var status = await selectCommand.ExecuteScalarAsync(cancellationToken);

        if (status is "active")
        {
            return false;
        }

        throw new InvalidOperationException("Failed to activate user directory entry.");
    }

    // Find the actual phone number among matching hashes
    private async Task<UserDirectoryEntry?> FindMatchingAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string phone,
        byte[] hash,
        CancellationToken cancellationToken)
    {
        const string sql = """
                           SELECT
                               user_id,
                               public_id,
                               phone_enc,
                               status
                           FROM user_directory
                           WHERE phone_hash = @phone_hash;
                           """;

        await using var command = new NpgsqlCommand(
            sql,
            connection,
            transaction);

        command.Parameters.AddWithValue("phone_hash", hash);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        UserDirectoryEntry? match = null;

        while (await reader.ReadAsync(cancellationToken))
        {
            var userId = reader.GetGuid(0);
            var publicId = reader.GetInt64(1);

            var encryptedPhone = reader.GetFieldValue<byte[]>(2);
            var status = reader.GetString(3);

            if (!_phoneSecurity.Matches(
                    userId,
                    phone,
                    encryptedPhone))
            {
                continue;
            }

            if (match is not null)
            {
                throw new InvalidOperationException("Duplicate phone number in user directory.");
            }

            match = new UserDirectoryEntry(
                userId,
                publicId,
                status);
        }

        return match;
    }

    // Acquire a transaction-level advisory lock
    private static async Task LockPhoneAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        byte[] hash,
        CancellationToken cancellationToken)
    {
        var lockKey =
            BinaryPrimitives.ReadInt64BigEndian(hash);

        const string sql = """SELECT pg_advisory_xact_lock(@lock_key);""";

        await using var command = new NpgsqlCommand(
            sql,
            connection,
            transaction);

        command.Parameters.AddWithValue("lock_key", lockKey);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Insert only a verified external identity for an existing active account. Never creates/merges users.
    public async Task LinkProviderAsync(Guid userId, string provider, string providerUserId, DateTime authorizationExpiresAt,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || provider is not ("tg" or "ya") ||
            string.IsNullOrWhiteSpace(providerUserId) || providerUserId.Length > 255)
            throw new ArgumentException("Invalid provider link parameters.");
        await using var connection = await _postgres.OpenPrimaryConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Same identity lock as login/registration; then serialize the target user's provider slot.
        // Separate commands make lock order explicit, including when both keys happen to hash identically.
        foreach (var key in new[] { $"{provider}:{providerUserId}", $"link:{userId:D}:{provider}" })
        {
            await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0));", connection, transaction);
            command.Parameters.AddWithValue("key", key);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        const string sql = """
            WITH target AS MATERIALIZED (
                SELECT user_id FROM user_directory
                WHERE user_id = @user AND status = 'active' FOR SHARE
            ), existing AS MATERIALIZED (
                SELECT user_id, provider_user_id FROM user_account_provider
                WHERE provider = @provider AND (user_id = @user OR provider_user_id = @identity)
            ), inserted AS (
                INSERT INTO user_account_provider(user_id, provider, provider_user_id)
                SELECT user_id, @provider, @identity FROM target
                WHERE NOT EXISTS (SELECT 1 FROM existing) AND clock_timestamp() < @expires
                ON CONFLICT DO NOTHING RETURNING user_id
            )
            SELECT CASE
                WHEN clock_timestamp() >= @expires OR NOT EXISTS (SELECT 1 FROM target) THEN -2
                WHEN EXISTS (SELECT 1 FROM existing WHERE user_id <> @user OR provider_user_id <> @identity) THEN -1
                WHEN EXISTS (SELECT 1 FROM inserted) OR
                     EXISTS (SELECT 1 FROM existing WHERE user_id = @user AND provider_user_id = @identity) THEN 1
                ELSE -1 END;
            """;
        await using var write = new NpgsqlCommand(sql, connection, transaction);
        write.Parameters.AddWithValue("user", userId);
        write.Parameters.AddWithValue("provider", provider);
        write.Parameters.AddWithValue("identity", providerUserId);
        write.Parameters.AddWithValue("expires", authorizationExpiresAt);
        var result = (int)(await write.ExecuteScalarAsync(cancellationToken))!;
        if (result == -2) throw new BackendException("FORBIDDEN");
        if (result != 1) throw new BackendException("CONFLICT");
        await transaction.CommitAsync(cancellationToken);
    }

    // Resolve or create an account using an external provider
    public async Task<UserDirectoryEntry> GetOrCreateProviderPendingAsync(
        string provider,
        string providerUserId,
        CancellationToken cancellationToken = default)
    {
        if (provider is not ("tg" or "ya") || string.IsNullOrWhiteSpace(providerUserId) || providerUserId.Length > 255)
        {
            throw new ArgumentException("Invalid provider parameters.");
        }

        await using var connection = await _postgres.OpenPrimaryConnectionAsync(cancellationToken);

        await using var transaction = await connection.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        // Prevent concurrent registration of the same provider account
        const string lockSql = """
                               SELECT pg_advisory_xact_lock(
                                   hashtextextended(@provider_key, 0)
                               );
                               """;

        await using var lockCommand = new NpgsqlCommand(
            lockSql,
            connection,
            transaction);

        lockCommand.Parameters.AddWithValue("provider_key", $"{provider}:{providerUserId}");

        await lockCommand.ExecuteNonQueryAsync(cancellationToken);

        const string selectSql = """
                                 SELECT
                                     d.user_id,
                                     d.public_id,
                                     d.status
                                 FROM user_account_provider p
                                 JOIN user_directory d
                                     ON d.user_id = p.user_id
                                 WHERE p.provider = @provider
                                   AND p.provider_user_id = @provider_user_id;
                                 """;

        UserDirectoryEntry? existing = null;

        await using (var selectCommand = new NpgsqlCommand(selectSql, connection, transaction))
        {
            selectCommand.Parameters.AddWithValue("provider", provider);
            selectCommand.Parameters.AddWithValue("provider_user_id", providerUserId);

            await using var reader = await selectCommand.ExecuteReaderAsync(cancellationToken);

            if (await reader.ReadAsync(cancellationToken))
            {
                existing = new UserDirectoryEntry(
                    reader.GetGuid(0),
                    reader.GetInt64(1),
                    reader.GetString(2));
            }
        }

        if (existing is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return existing;
        }

        var userId = Guid.CreateVersion7();

        const string insertSql = """
                                 INSERT INTO user_directory (
                                     user_id,
                                     status
                                 )
                                 VALUES (
                                     @user_id,
                                     'pending'
                                 )
                                 RETURNING public_id;
                                 """;

        await using var insertCommand = new NpgsqlCommand(
            insertSql,
            connection,
            transaction);

        insertCommand.Parameters.AddWithValue("user_id", userId);

        var result = await insertCommand.ExecuteScalarAsync(cancellationToken);

        if (result is not long publicId)
        {
            throw new InvalidOperationException("Failed to create user directory entry.");
        }

        const string providerSql = """
                                   INSERT INTO user_account_provider (
                                       user_id,
                                       provider,
                                       provider_user_id
                                   )
                                   VALUES (
                                       @user_id,
                                       @provider,
                                       @provider_user_id
                                   );
                                   """;

        await using var providerCommand = new NpgsqlCommand(
            providerSql,
            connection,
            transaction);

        providerCommand.Parameters.AddWithValue("user_id", userId);
        providerCommand.Parameters.AddWithValue("provider", provider);
        providerCommand.Parameters.AddWithValue("provider_user_id", providerUserId);

        await providerCommand.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new UserDirectoryEntry(
            userId,
            publicId,
            "pending");
    }
}
