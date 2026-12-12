using System.Net;
using System.Security.Cryptography;
using AuthService.Tokens;
using Npgsql;
using NpgsqlTypes;
using Shared.Infrastructure.PostgreSQL.Sharding;

namespace AuthService.Repositories;

public sealed class SessionRepository
{
    private const string ShardGroup = "identity";
    private readonly IShardRouter _router;

    public SessionRepository(IShardRouter router)
    {
        _router = router;
    }

    // Create a session bound to the device authentication key
    public async Task<SessionEntry?> CreateVerifiedAsync(
        Guid userId,
        Guid sessionId,
        string deviceId,
        byte[] refreshTokenHash,
        byte[] authKeyThumbprint,
        string language,
        string provider,
        IPAddress? ipAddress,
        int ttlSeconds,
        CancellationToken cancellationToken = default)
    {
        ValidateHash(refreshTokenHash);
        ValidateHash(authKeyThumbprint);

        if (userId == Guid.Empty ||
            sessionId == Guid.Empty ||
            string.IsNullOrWhiteSpace(deviceId) ||
            deviceId.Length > 255 ||
            string.IsNullOrWhiteSpace(provider) ||
            provider.Length > 20 ||
            language is not ("ru" or "en") ||
            ttlSeconds <= 0)
        {
            throw new ArgumentException("Invalid session parameters.");
        }

        return await _router.ExecuteInTransactionAsync<SessionEntry?>(
            ShardGroup,
            userId,
            async (connection, transaction, ct) =>
            {
                if (!await IsUserAllowedAsync(
                        connection, transaction, userId, ct))
                {
                    return null;
                }

                const string sql = """
                                   INSERT INTO user_sessions (
                                       id,
                                       user_id,
                                       device_id,
                                       refresh_token_hash,
                                       auth_key_thumbprint,
                                       language,
                                       provider,
                                       ip_address,
                                       is_verified,
                                       last_active_at,
                                       expires_at
                                   )
                                   VALUES (
                                       @session_id,
                                       @user_id,
                                       @device_id,
                                       @refresh_token_hash,
                                       @auth_key_thumbprint,
                                       @language,
                                       @provider,
                                       @ip_address,
                                       TRUE,
                                       NOW(),
                                       clock_timestamp()
                                           + @ttl_seconds * INTERVAL '1 second'
                                   )
                                   RETURNING
                                       language,
                                       expires_at,
                                       auth_key_thumbprint;
                                   """;

                await using var command = new NpgsqlCommand(
                    sql, connection, transaction);

                command.Parameters.AddWithValue("session_id", sessionId);
                command.Parameters.AddWithValue("user_id", userId);
                command.Parameters.AddWithValue("device_id", deviceId);
                command.Parameters.AddWithValue("refresh_token_hash", refreshTokenHash);
                command.Parameters.AddWithValue("auth_key_thumbprint", authKeyThumbprint);
                command.Parameters.AddWithValue("language", language);
                command.Parameters.AddWithValue("provider", provider);
                command.Parameters.AddWithValue("ttl_seconds", ttlSeconds);

                command.Parameters.Add("ip_address", NpgsqlDbType.Inet).Value =
                    ipAddress is null ? DBNull.Value : ipAddress;

                await using var reader = await command.ExecuteReaderAsync(ct);

                if (!await reader.ReadAsync(ct))
                {
                    throw new InvalidOperationException("Failed to create user session.");
                }

                return new SessionEntry(
                    sessionId,
                    userId,
                    reader.GetString(0),
                    reader.GetDateTime(1),
                    reader.GetFieldValue<byte[]>(2));
            },
            cancellationToken);
    }

    // Validate a refresh token and its device key binding
    public async Task<SessionEntry?> RefreshAsync(
        string refreshToken,
        byte[] verifiedThumbprint,
        CancellationToken cancellationToken = default)
    {
        ValidateHash(verifiedThumbprint);

        if (!RefreshTokenService.TryReadRoute(
                refreshToken, out var userId, out var sessionId))
        {
            return null;
        }

        var tokenHash = RefreshTokenService.Hash(refreshToken);

        return await _router.ExecuteInTransactionAsync<SessionEntry?>(
            ShardGroup,
            userId,
            async (connection, transaction, ct) =>
            {
                if (!await IsUserAllowedAsync(
                        connection, transaction, userId, ct))
                {
                    return null;
                }

                const string selectSql = """
                                         SELECT
                                             refresh_token_hash,
                                             auth_key_thumbprint
                                         FROM user_sessions
                                         WHERE id = @session_id
                                           AND user_id = @user_id
                                           AND is_verified = TRUE
                                           AND revoked_at IS NULL
                                           AND expires_at > clock_timestamp()
                                         FOR UPDATE;
                                         """;

                await using (
                    var selectCommand = new NpgsqlCommand(selectSql, connection, transaction))
                {
                    selectCommand.Parameters.AddWithValue("session_id", sessionId);
                    selectCommand.Parameters.AddWithValue("user_id", userId);

                    await using var reader = await selectCommand.ExecuteReaderAsync(ct);

                    if (!await reader.ReadAsync(ct) ||
                        reader.IsDBNull(0))
                    {
                        return null;
                    }

                    var storedHash = reader.GetFieldValue<byte[]>(0);
                    var storedThumbprint = reader.GetFieldValue<byte[]>(1);

                    var tokenMatches = CryptographicOperations.FixedTimeEquals( storedHash, tokenHash);
                    var keyMatches = CryptographicOperations.FixedTimeEquals( storedThumbprint, verifiedThumbprint);

                    if (!tokenMatches || !keyMatches)
                    {
                        return null;
                    }
                }

                const string updateSql = """
                                         UPDATE user_sessions
                                         SET last_active_at = clock_timestamp()
                                         WHERE id = @session_id
                                           AND user_id = @user_id
                                           AND expires_at > clock_timestamp()
                                         RETURNING
                                             language,
                                             expires_at,
                                             auth_key_thumbprint;
                                         """;

                await using var updateCommand = new NpgsqlCommand(
                    updateSql,
                    connection,
                    transaction);

                updateCommand.Parameters.AddWithValue("session_id", sessionId);
                updateCommand.Parameters.AddWithValue("user_id", userId);

                await using var updatedReader =
                    await updateCommand.ExecuteReaderAsync(ct);

                if (!await updatedReader.ReadAsync(ct))
                {
                    return null;
                }

                return new SessionEntry(
                    sessionId,
                    userId,
                    updatedReader.GetString(0),
                    updatedReader.GetDateTime(1),
                    updatedReader.GetFieldValue<byte[]>(2));
            },
            cancellationToken);
    }

    // Revoke a user session
    public async Task<bool> RevokeAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        return await _router.ExecuteInTransactionAsync<bool>(
            ShardGroup,
            userId,
            async (connection, transaction, ct) =>
            {
                const string sql = """
                                   UPDATE user_sessions
                                   SET
                                       revoked_at = clock_timestamp(),
                                       refresh_token_hash = NULL
                                   WHERE id = @session_id
                                     AND user_id = @user_id
                                     AND revoked_at IS NULL;
                                   """;

                await using var command = new NpgsqlCommand(
                    sql,
                    connection,
                    transaction);

                command.Parameters.AddWithValue("session_id", sessionId);
                command.Parameters.AddWithValue("user_id", userId);

                return await command.ExecuteNonQueryAsync(ct) == 1;
            },
            cancellationToken);
    }

    // Check and lock the user against concurrent modification
    private static async Task<bool> IsUserAllowedAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid userId,
        CancellationToken cancellationToken)
    {
        const string sql = """
                           SELECT is_blocked
                           FROM users
                           WHERE user_id = @user_id
                           FOR SHARE;
                           """;

        await using var command = new NpgsqlCommand(
            sql,
            connection,
            transaction);

        command.Parameters.AddWithValue("user_id", userId);

        var result = await command.ExecuteScalarAsync(cancellationToken);

        return result is false;
    }

    private static void ValidateHash(byte[] hash)
    {
        ArgumentNullException.ThrowIfNull(hash);

        if (hash.Length != 32)
        {
            throw new ArgumentException("Hash must contain 32 bytes.");
        }
    }
}