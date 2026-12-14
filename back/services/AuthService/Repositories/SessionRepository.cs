using System.Net;
using System.Security.Cryptography;
using AuthService.Tokens;
using AuthService.Models.Auth;
using AuthService.Security;
using Shared.Infrastructure.Errors;
using Npgsql;
using NpgsqlTypes;
using Shared.Infrastructure.PostgreSQL.Sharding;

namespace AuthService.Repositories;

public sealed class SessionRepository
{
    private const string ShardGroup = "identity";
    private readonly IShardRouter _router;
    private readonly int _verifyAfterSeconds;

    public SessionRepository(
        IShardRouter router,
        IConfiguration configuration)
    {
        _router = router;

        _verifyAfterSeconds = configuration.GetValue("AUTH_SESSION_VERIFY_AFTER_SECONDS", 259200);

        if (_verifyAfterSeconds <= 0)
        {
            throw new InvalidOperationException("Invalid session verification delay.");
        }
    }

    // Create a session bound to the device authentication key
    public async Task<SessionCreationResult?> CreateAsync(
        Guid userId,
        Guid sessionId,
        string deviceId,
        byte[] refreshTokenHash,
        byte[] authKeyThumbprint,
        string language,
        string provider,
        IPAddress? ipAddress,
        int ttlSeconds,
        CancellationToken cancellationToken = default,
        QrApprover? qrApprover = null)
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
        if (qrApprover is not null && (qrApprover.UserId != userId || qrApprover.SessionId == Guid.Empty ||
                                      qrApprover.Thumbprint.Length != 32 || provider != "qr"))
            throw new ArgumentException("Invalid QR approver.");
        if (provider == "qr" && qrApprover is null) throw new ArgumentException("QR requires a trusted approver.");

        return await _router.ExecuteInTransactionAsync<SessionCreationResult?>(
            ShardGroup,
            userId,
            async (connection, transaction, ct) =>
            {
                var allowed = qrApprover is null
                    ? await IsUserAllowedAsync(connection, transaction, userId, ct)
                    : await IsQrApproverAllowedAsync(connection, transaction, qrApprover, ct);
                if (!allowed)
                {
                    return null;
                }

                const string sql = """
                                   WITH recovery AS MATERIALIZED (
                                       SELECT
                                           salt,
                                           encrypted_master_key,
                                           nonce,
                                           tag
                                       FROM user_recovery_keys
                                       WHERE user_id = @user_id
                                         AND NOT @trusted_qr
                                   ),
                                   created_session AS (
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
                                       SELECT
                                           @session_id,
                                           @user_id,
                                           @device_id,
                                           @refresh_token_hash,
                                           @auth_key_thumbprint,
                                           @language,
                                           @provider,
                                           @ip_address,
                                           NOT @trusted_qr AND NOT EXISTS (SELECT 1 FROM recovery),
                                           NOW(),
                                           clock_timestamp()
                                               + @ttl_seconds * INTERVAL '1 second'
                                       WHERE NOT @trusted_qr OR EXISTS (
                                           SELECT 1 FROM user_sessions
                                           WHERE id = @approver_session AND user_id = @user_id
                                             AND expires_at > clock_timestamp()
                                       )
                                       RETURNING
                                           language,
                                           expires_at,
                                           auth_key_thumbprint,
                                           is_verified
                                   )
                                   SELECT
                                       s.language,
                                       s.expires_at,
                                       s.auth_key_thumbprint,
                                       s.is_verified,
                                       r.salt,
                                       r.encrypted_master_key,
                                       r.nonce,
                                       r.tag
                                   FROM created_session s
                                   LEFT JOIN recovery r ON TRUE;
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
                command.Parameters.AddWithValue("trusted_qr", qrApprover is not null);
                command.Parameters.AddWithValue("approver_session", qrApprover?.SessionId ?? Guid.Empty);

                command.Parameters.Add("ip_address", NpgsqlDbType.Inet).Value =
                    ipAddress is null ? DBNull.Value : ipAddress;

                await using var reader = await command.ExecuteReaderAsync(ct);

                if (!await reader.ReadAsync(ct))
                {
                    if (qrApprover is not null) return null;
                    throw new InvalidOperationException("Failed to create user session.");
                }

                var session = new SessionEntry(
                    sessionId,
                    userId,
                    reader.GetString(0),
                    reader.GetDateTime(1),
                    reader.GetFieldValue<byte[]>(2),
                    reader.GetBoolean(3));

                RecoveryKeyEntry? recoveryKey = reader.IsDBNull(4)
                    ? null
                    : new RecoveryKeyEntry(
                        reader.GetFieldValue<byte[]>(4),
                        reader.GetFieldValue<byte[]>(5),
                        reader.GetFieldValue<byte[]>(6),
                        reader.GetFieldValue<byte[]>(7));

                return new SessionCreationResult(session, recoveryKey);
            },
            cancellationToken);
    }

    // Validate a refresh token and its device key binding
    public async Task<SessionEntry?> RefreshAsync(
        string refreshToken,
        byte[] verifiedThumbprint,
        CancellationToken cancellationToken = default,
        string? replacementRefreshToken = null,
        int renewalTtlSeconds = 15552000)
    {
        ValidateHash(verifiedThumbprint);

        if (!RefreshTokenService.TryReadRoute(
                refreshToken, out var userId, out var sessionId))
        {
            return null;
        }

        var tokenHash = RefreshTokenService.Hash(refreshToken);
        var renew = replacementRefreshToken is not null;
        if (renew && (renewalTtlSeconds <= 0 || renewalTtlSeconds > 15552000 ||
            !RefreshTokenService.TryReadRoute(replacementRefreshToken, out var newUser, out var newSession) ||
            newUser != userId || newSession != sessionId)) throw new ArgumentException("Invalid session renewal.");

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
                                             auth_key_thumbprint,
                                             is_verified,
                                             expires_at <= clock_timestamp() + INTERVAL '90 days'
                                         FROM user_sessions
                                         WHERE id = @session_id
                                           AND user_id = @user_id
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

                    var tokenMatches = CryptographicOperations.FixedTimeEquals(storedHash, tokenHash);
                    var keyMatches = CryptographicOperations.FixedTimeEquals(storedThumbprint, verifiedThumbprint);

                    if (!tokenMatches || !keyMatches)
                    {
                        return null;
                    }
                    if (renew && !reader.GetBoolean(2)) throw new BackendException("FORBIDDEN");
                    if (renew && !reader.GetBoolean(3)) throw new BackendException("CONFLICT");
                }

                const string updateSql = """
                                         UPDATE user_sessions
                                         SET
                                             last_active_at = clock_timestamp(),
                                             refresh_token_hash = CASE WHEN @renew THEN @new_hash ELSE refresh_token_hash END,
                                             token_rotated_at = CASE WHEN @renew THEN clock_timestamp() ELSE token_rotated_at END,
                                             expires_at = CASE WHEN @renew THEN clock_timestamp() + @ttl * INTERVAL '1 second' ELSE expires_at END,
                                             is_verified = is_verified OR (
                                                 created_at <= clock_timestamp() - @verify_after_seconds * INTERVAL '1 second'
                                             )
                                         WHERE id = @session_id
                                           AND user_id = @user_id
                                           AND expires_at > clock_timestamp()
                                         RETURNING
                                             language,
                                             expires_at,
                                             auth_key_thumbprint,
                                             is_verified;
                                         """;

                await using var updateCommand = new NpgsqlCommand(
                    updateSql,
                    connection,
                    transaction);

                updateCommand.Parameters.AddWithValue("session_id", sessionId);
                updateCommand.Parameters.AddWithValue("user_id", userId);
                updateCommand.Parameters.AddWithValue("verify_after_seconds", _verifyAfterSeconds);
                updateCommand.Parameters.AddWithValue("renew", renew);
                updateCommand.Parameters.AddWithValue("new_hash", renew ? RefreshTokenService.Hash(replacementRefreshToken!) : tokenHash);
                updateCommand.Parameters.AddWithValue("ttl", renewalTtlSeconds);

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
                    updatedReader.GetFieldValue<byte[]>(2),
                    updatedReader.GetBoolean(3));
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

    public Task<bool> IsQrApproverAllowedAsync(QrApprover approver, CancellationToken cancellationToken = default) =>
        _router.ExecuteInTransactionAsync(ShardGroup, approver.UserId,
            (connection, transaction, ct) => IsQrApproverAllowedAsync(connection, transaction, approver, ct), cancellationToken);

    public Task<CurrentSession> ReadCurrentAsync(ProviderLinkSession identity, CancellationToken cancellationToken) =>
        _router.ExecuteInTransactionAsync(ShardGroup, identity.UserId,
            (connection, transaction, ct) => ReadCurrentAsync(connection, transaction, identity, false, ct), cancellationToken);

    public Task<bool> InitializeDeviceAsync(ProviderLinkSession identity, DeviceInfoRequest request,
        Func<CancellationToken, Task> validateVersion, CancellationToken cancellationToken) =>
        _router.ExecuteInTransactionAsync(ShardGroup, identity.UserId, async (connection, transaction, ct) =>
        {
            var session = await ReadCurrentAsync(connection, transaction, identity, true, ct);
            if (!string.IsNullOrEmpty(session.Platform) && !string.IsNullOrEmpty(session.DeviceName) && !string.IsNullOrEmpty(session.AppVersion))
                throw new BackendException("CONFLICT");
            // Validate current authorization first and keep it stable during the bounded platform lookup.
            // Only identity is written; this is not a cross-database commit or an external provider call.
            await validateVersion(ct);
            const string sql = """
                UPDATE user_sessions SET app_version=@version, device_name=@device, platform=@platform
                WHERE user_id=@user AND id=@session AND expires_at > clock_timestamp();
                """;
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("user", identity.UserId);
            command.Parameters.AddWithValue("session", identity.SessionId);
            command.Parameters.AddWithValue("version", request.AppVersion);
            command.Parameters.AddWithValue("device", request.DeviceName);
            command.Parameters.AddWithValue("platform", request.Platform);
            if (await command.ExecuteNonQueryAsync(ct) != 1) throw new BackendException("UNAUTHORIZED");
            return true;
        }, cancellationToken);

    internal static async Task<CurrentSession> ReadCurrentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        ProviderLinkSession identity, bool lockForUpdate, CancellationToken ct)
    {
        // Lock user first, then the session, consistently with existing refresh/session creation.
        const string userSql = "SELECT is_blocked FROM users WHERE user_id=@user FOR SHARE";
        await using var user = new NpgsqlCommand(userSql, connection, transaction);
        user.Parameters.AddWithValue("user", identity.UserId);
        var blocked = await user.ExecuteScalarAsync(ct);
        if (blocked is not bool) throw new BackendException("UNAUTHORIZED");
        if (blocked is true) throw new BackendException("AUTH_USER_BLOCKED");
        const string sql = """
            SELECT device_id, language, platform, app_version, device_name, is_verified, expires_at,
                   expires_at <= clock_timestamp() + INTERVAL '90 days',
                   is_verified AND created_at <= clock_timestamp() - INTERVAL '3 days'
            FROM user_sessions
            WHERE user_id=@user AND id=@session AND auth_key_thumbprint=@jkt
              AND revoked_at IS NULL AND expires_at > clock_timestamp()
            """;
        await using var command = new NpgsqlCommand(sql + (lockForUpdate ? " FOR UPDATE" : " FOR SHARE"), connection, transaction);
        command.Parameters.AddWithValue("user", identity.UserId);
        command.Parameters.AddWithValue("session", identity.SessionId);
        command.Parameters.AddWithValue("jkt", identity.Thumbprint);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new BackendException("UNAUTHORIZED");
        return new(identity.UserId, identity.SessionId, reader.GetString(0), reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetBoolean(5), reader.GetDateTime(6),
            reader.GetBoolean(7), reader.GetBoolean(8));
    }

    // Both rows remain locked until the new session commits, fencing concurrent blocking/revocation.
    private static async Task<bool> IsQrApproverAllowedAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, QrApprover approver, CancellationToken ct)
        => await ReadVerifiedSessionExpiryAsync(connection, transaction, approver.UserId, approver.SessionId, approver.Thumbprint, ct) is not null;

    public async Task EnsureProviderLinkAllowedAsync(ProviderLinkSession session, CancellationToken ct)
    {
        await WithProviderLinkAuthorizationAsync(session, (_, _) => Task.CompletedTask, ct);
    }

    // Hold shard read locks only for the short directory write, never during provider HTTP requests.
    // This is NOT a distributed transaction: the directory callback may commit before this read-only transaction ends.
    public Task WithProviderLinkAuthorizationAsync(ProviderLinkSession session,
        Func<DateTime, CancellationToken, Task> write, CancellationToken cancellationToken) =>
        _router.ExecuteInTransactionAsync(ShardGroup, session.UserId, async (connection, transaction, ct) =>
        {
            var expires = await ReadVerifiedSessionExpiryAsync(connection, transaction, session.UserId,
                session.SessionId, session.Thumbprint, ct);
            if (expires is null) throw new BackendException("FORBIDDEN");
            await write(expires.Value, ct);
            return true;
        }, cancellationToken);

    private static async Task<DateTime?> ReadVerifiedSessionExpiryAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId, Guid sessionId, byte[] thumbprint, CancellationToken ct)
    {
        const string sql = """
            SELECT s.expires_at
            FROM users u JOIN user_sessions s ON s.user_id = u.user_id
            WHERE u.user_id = @user_id AND s.id = @session_id
              AND NOT u.is_blocked AND s.is_verified
              AND s.revoked_at IS NULL AND s.expires_at > clock_timestamp()
              AND s.auth_key_thumbprint = @jkt
            FOR SHARE OF u, s;
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("session_id", sessionId);
        command.Parameters.AddWithValue("jkt", thumbprint);
        return await command.ExecuteScalarAsync(ct) is DateTime expires ? expires : null;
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
