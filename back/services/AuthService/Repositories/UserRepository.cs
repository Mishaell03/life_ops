using AuthService.Models.Auth;
using AuthService.Security;
using Npgsql;
using NpgsqlTypes;
using Shared.Infrastructure.PostgreSQL.Sharding;
using Shared.Infrastructure.Errors;

namespace AuthService.Repositories;

public sealed class UserRepository
{
    private const string ShardGroup = "identity";

    private readonly IShardRouter _router;
    private readonly PhoneSecurity _phoneSecurity;

    public UserRepository(
        IShardRouter router,
        PhoneSecurity phoneSecurity)
    {
        _router = router;
        _phoneSecurity = phoneSecurity;
    }

    // Find a user on the corresponding shard
    public async Task<IdentityUser?> FindByIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _router.ExecuteInTransactionAsync<IdentityUser?>(
            ShardGroup,
            userId,
            async (connection, transaction, ct) =>
            {
                const string sql = """
                    SELECT
                        user_id,
                        public_id,
                        is_blocked
                    FROM users
                    WHERE user_id = @user_id;
                    """;

                await using var command = new NpgsqlCommand(
                    sql,
                    connection,
                    transaction);

                command.Parameters.AddWithValue("user_id", userId);

                await using var reader = await command.ExecuteReaderAsync(ct);

                if (!await reader.ReadAsync(ct))
                {
                    return null;
                }

                return new IdentityUser(
                    reader.GetGuid(0),
                    reader.GetInt64(1),
                    reader.GetBoolean(2));
            },
            cancellationToken);
    }

    public Task<ProfileResponse> GetProfileAsync(
        ProviderLinkSession identity,
        CancellationToken cancellationToken = default) =>
        _router.ExecuteInTransactionAsync(ShardGroup, identity.UserId, async (connection, transaction, ct) =>
        {
            // Validate and lock the current user/session before exposing personal data.
            await SessionRepository.ReadCurrentAsync(connection, transaction, identity, false, ct);
            const string sql = "SELECT name, phone_enc FROM users WHERE user_id = @user_id;";
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("user_id", identity.UserId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new BackendException("UNAUTHORIZED");
            return new ProfileResponse(
                reader.IsDBNull(0) ? null : reader.GetString(0),
                reader.IsDBNull(1) ? null : _phoneSecurity.Decrypt(identity.UserId, reader.GetFieldValue<byte[]>(1)),
                null); // Email is not stored in the current identity schema.
        }, cancellationToken);

    // Idempotently create a user on the corresponding shard
    // Must only be called during verified registration
    public async Task<IdentityUser> EnsureCreatedAsync(
        UserDirectoryEntry entry,
        string? phone,
        CancellationToken cancellationToken = default,
        string? name = null,
        string? image = null)
    {
        if (entry.Status != "pending")
        {
            throw new InvalidOperationException("User directory entry must be pending.");
        }

        var normalized = phone is null ? null : PhoneNormalizer.Normalize(phone);
        var encryptedPhone = normalized is null
            ? null
            : _phoneSecurity.Encrypt(entry.UserId, normalized);

        return await _router.ExecuteInTransactionAsync<IdentityUser>(
            ShardGroup,
            entry.UserId,
            async (connection, transaction, ct) =>
            {
                // Concurrent creation of the same row can race on either user_id or public_id.
                // Ignore both unique conflicts, then verify the exact persisted identity below.
                const string insertSql = """
                    INSERT INTO users (
                        user_id,
                        public_id,
                        phone_enc,
                        name,
                        img
                    )
                    VALUES (
                        @user_id,
                        @public_id,
                        @phone_enc,
                        @name,
                        @image
                    )
                    ON CONFLICT DO NOTHING;
                    """;

                await using var insertCommand = new NpgsqlCommand(
                    insertSql,
                    connection,
                    transaction);

                insertCommand.Parameters.AddWithValue("user_id", entry.UserId);
                insertCommand.Parameters.AddWithValue("public_id", entry.PublicId);
                insertCommand.Parameters.Add("phone_enc", NpgsqlDbType.Bytea).Value =
                    encryptedPhone is null ? DBNull.Value : encryptedPhone;
                insertCommand.Parameters.Add("name", NpgsqlDbType.Varchar).Value = (object?)name ?? DBNull.Value;
                insertCommand.Parameters.Add("image", NpgsqlDbType.Varchar).Value = (object?)image ?? DBNull.Value;

                await insertCommand.ExecuteNonQueryAsync(ct);

                const string selectSql = """
                    SELECT
                        user_id,
                        public_id,
                        phone_enc,
                        is_blocked
                    FROM users
                    WHERE user_id = @user_id;
                    """;

                await using var selectCommand = new NpgsqlCommand(
                    selectSql,
                    connection,
                    transaction);

                selectCommand.Parameters.AddWithValue("user_id", entry.UserId);

                await using var reader = await selectCommand.ExecuteReaderAsync(ct);

                if (!await reader.ReadAsync(ct))
                {
                    throw new InvalidOperationException("User was not found after creation.");
                }

                var userId = reader.GetGuid(0);
                var publicId = reader.GetInt64(1);
                var isBlocked = reader.GetBoolean(3);

                if (userId != entry.UserId || publicId != entry.PublicId)
                {
                    throw new InvalidOperationException("User directory and shard data mismatch.");
                }

                if (normalized is not null &&
                    (reader.IsDBNull(2) || !_phoneSecurity.Matches(
                        userId,
                        normalized,
                        reader.GetFieldValue<byte[]>(2))))
                {
                    throw new InvalidOperationException("User phone mismatch.");
                }

                return new IdentityUser(
                    userId,
                    publicId,
                    isBlocked);
            },
            cancellationToken);
    }
}
