using System.Net;
using System.Globalization;
using AuthService.Models.Auth;
using AuthService.Repositories;
using AuthService.Security;
using AuthService.Tokens;
using AuthService.Verification;
using Shared.Infrastructure.Errors;
using Shared.Web.Security.DPoP;
using StackExchange.Redis;
using Npgsql;
using Shared.Infrastructure.Extensions;

namespace AuthService.Services;

public sealed class AuthenticationService
{
    private readonly UserDirectoryRepository _directory;
    private readonly UserRepository _users;
    private readonly SessionRepository _sessions;
    private readonly RecoveryKeyRepository _recoveryKeys;

    private readonly VerificationCodeService _verification;
    private readonly TelegramVerificationService _telegram;
    private readonly YandexVerificationService _yandex;
    private readonly DpopProofValidator _dpop;
    private readonly AccessTokenService _accessTokens;

    private readonly string _verificationMode;
    private readonly bool _isDevelopment;
    private readonly int _refreshTtl;

    public AuthenticationService(
        UserDirectoryRepository directory,
        UserRepository users,
        SessionRepository sessions,
        RecoveryKeyRepository recoveryKeys,
        VerificationCodeService verification,
        TelegramVerificationService telegram,
        YandexVerificationService yandex,
        DpopProofValidator dpop,
        AccessTokenService accessTokens,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        _directory = directory;
        _users = users;
        _sessions = sessions;
        _recoveryKeys = recoveryKeys;

        _verification = verification;
        _telegram = telegram;
        _yandex = yandex;
        _dpop = dpop;
        _accessTokens = accessTokens;

        _verificationMode = configuration["AUTH_VERIFICATION_MODE"] ?? "production";
        _isDevelopment = environment.IsDevelopment();

        _refreshTtl = configuration.GetValue("AUTH_REFRESH_TTL_SECONDS", 15552000);

        if (_refreshTtl is <= 0 or > 15552000)
        {
            throw new InvalidOperationException("Invalid refresh token TTL.");
        }
    }

    // Start phone verification
    public async Task<VerificationResponse> StartAsync(
        StartVerificationRequest request,
        string? proof,
        string targetUri,
        CancellationToken cancellationToken = default)
    {
        EnsureVerificationAvailable();

        var phone = PhoneNormalizer.Normalize(request.Phone);
        var thumbprint = await ValidateProofAsync(proof, targetUri, cancellationToken);

        var challenge = await ExecuteRedisAsync(ct =>
            _verification.CreateAsync(
                phone,
                request.DeviceId,
                VerificationChannel.Sms,
                thumbprint, ct), cancellationToken);

        if (_verificationMode == "console")
        {
            Console.WriteLine($"Development verification code: {challenge.Code}");
        }

        return new VerificationResponse(
            challenge.ChallengeId,
            challenge.ExpiresIn);
    }

    // Verify phone, resolve account and create a session
    public async Task<VerifyResponse> VerifyAsync(
        CompleteVerificationRequest request,
        string? proof,
        string targetUri,
        IPAddress? ipAddress,
        CancellationToken cancellationToken = default)
    {
        EnsureVerificationAvailable();

        if (request.ChallengeId == Guid.Empty || request.Language is not ("ru" or "en"))
        {
            throw new BackendException("BAD_REQUEST");
        }

        var phone = PhoneNormalizer.Normalize(request.Phone);

        var thumbprint = await ValidateProofAsync(proof, targetUri, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var result = await ExecuteRedisAsync(ct =>
            _verification.VerifyAsync(
                request.ChallengeId,
                phone,
                request.DeviceId,
                VerificationChannel.Sms,
                thumbprint,
                request.Code, ct), cancellationToken);

        EnsureVerified(result);

        var entry = await ExecuteIdentityAsync(ct => _directory.GetOrCreatePendingAsync(phone, ct), cancellationToken);
        var user = await ExecuteIdentityAsync(ct => ResolveUserAsync(entry, phone, ct), cancellationToken);

        if (user.IsBlocked)
        {
            throw new BackendException("AUTH_USER_BLOCKED");
        }

        return await CreateSessionAsync(
            user,
            request.DeviceId,
            request.Language,
            thumbprint,
            "sms",
            ipAddress,
            cancellationToken);
    }

    // Verify a Telegram challenge, resolve account and create a session
    public async Task<VerifyResponse?> TelegramAsync(
        TelegramVerificationRequest request,
        string? proof,
        string targetUri,
        IPAddress? ipAddress,
        CancellationToken cancellationToken = default,
        ProviderLinkSession? linkSession = null)
    {
        if (request.Intent is not ("login" or "link") || request.DeviceId == Guid.Empty ||
            request.Code is not { Length: 4 } ||
            !request.Code.All(char.IsAsciiDigit) ||
            request.Language is not ("ru" or "en"))
        {
            throw new BackendException("BAD_REQUEST");
        }

        var thumbprint = await ProviderProofAsync(request.Intent, linkSession, proof, targetUri, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var telegramId = await ExecuteRedisAsync(ct =>
            _telegram.VerifyAsync(request.DeviceId, request.Code, thumbprint).WaitAsync(ct), cancellationToken);

        if (request.Intent == "link")
        {
            await LinkVerifiedProviderAsync(linkSession!, "tg", telegramId.ToString(CultureInfo.InvariantCulture), cancellationToken);
            return null;
        }

        var entry = await ExecuteIdentityAsync(ct => _directory.GetOrCreateProviderPendingAsync(
            "tg",
            telegramId.ToString(CultureInfo.InvariantCulture),
            ct), cancellationToken);

        var user = await ExecuteIdentityAsync(ct => ResolveUserAsync(entry, null, ct), cancellationToken);

        if (user.IsBlocked)
        {
            throw new BackendException("AUTH_USER_BLOCKED");
        }

        return await CreateSessionAsync(
            user,
            request.DeviceId.ToString("D"),
            request.Language,
            thumbprint,
            "tg",
            ipAddress,
            cancellationToken);
    }

    // Initialize a device-bound Yandex Authorization Code + PKCE flow
    public async Task<YandexAuthorizationResponse> YandexAsync(
        YandexAuthorizationRequest request,
        string? proof,
        string targetUri,
        CancellationToken cancellationToken = default,
        IPAddress? clientIp = null,
        ProviderLinkSession? linkSession = null)
    {
        _yandex.EnsureAvailable();
        if (request.Intent is not ("login" or "link") || request.DeviceId == Guid.Empty || request.Language is not ("ru" or "en") ||
            request.Platform is not ("android" or "ios" or "web" or "windows" or "linux" or "macos"))
        {
            throw new BackendException("BAD_REQUEST");
        }
        var thumbprint = await ProviderProofAsync(request.Intent, linkSession, proof, targetUri, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return await ExecuteRedisAsync(ct => _yandex.CreateAsync(request, thumbprint, clientIp, linkSession).WaitAsync(ct), cancellationToken);
    }

    public async Task<VerifyResponse?> YandexCallbackAsync(
        YandexCallbackRequest request,
        string? proof,
        string targetUri,
        IPAddress? ipAddress,
        CancellationToken cancellationToken = default,
        ProviderLinkSession? linkSession = null)
    {
        _yandex.EnsureAvailable();
        if (request.Intent is not (null or "login" or "link") || request.DeviceId == Guid.Empty || request.State is not { Length: 43 } ||
            !request.State.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
            string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 2048)
        {
            throw new BackendException("BAD_REQUEST");
        }
        // A missing callback intent is resolved by the atomic Redis operation, not guessed from the client.
        var thumbprint = await ProviderProofAsync(request.Intent ?? (linkSession is null ? "login" : "link"),
            linkSession, proof, targetUri, cancellationToken);
        var identity = await ExecuteRedisAsync(ct => _yandex.VerifyAsync(request, thumbprint, ct, linkSession), cancellationToken);
        if (identity.Intent == "link")
        {
            await LinkVerifiedProviderAsync(linkSession!, "ya", identity.ProviderUserId, cancellationToken);
            return null;
        }
        var entry = await ExecuteIdentityAsync(ct => _directory.GetOrCreateProviderPendingAsync("ya", identity.ProviderUserId, ct), cancellationToken);
        var user = await ExecuteIdentityAsync(ct => ResolveUserAsync(entry, null, ct, identity.Name, identity.Image), cancellationToken);
        if (user.IsBlocked)
        {
            throw new BackendException("AUTH_USER_BLOCKED");
        }
        return await CreateSessionAsync(user, request.DeviceId.ToString("D"), identity.Language,
            thumbprint, "ya", ipAddress, cancellationToken);
    }

    private async Task<byte[]> ProviderProofAsync(string intent, ProviderLinkSession? linkSession, string? proof,
        string targetUri, CancellationToken ct)
    {
        if (intent == "login")
        {
            // A resource-authenticated request already spent this proof. Never perform a second replay check.
            if (linkSession is not null) throw new BackendException("BAD_REQUEST");
            return await ValidateProofAsync(proof, targetUri, ct);
        }
        if (linkSession is null) throw new BackendException("UNAUTHORIZED");
        await CheckLinkAuthorizationAsync(linkSession, ct);
        return linkSession.Thumbprint;
    }

    private async Task CheckLinkAuthorizationAsync(ProviderLinkSession session, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try { await _sessions.EnsureProviderLinkAllowedAsync(session, timeout.Token); }
        catch (Exception e) when (InfrastructureFailure.IsTemporary(e, ct))
        { throw new BackendException("SERVICE_UNAVAILABLE"); }
    }

    private async Task LinkVerifiedProviderAsync(ProviderLinkSession session, string provider, string identity, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await _sessions.WithProviderLinkAuthorizationAsync(session,
                (expires, token) => _directory.LinkProviderAsync(session.UserId, provider, identity, expires, token), timeout.Token);
        }
        catch (Exception e) when (InfrastructureFailure.IsTemporary(e, ct))
        { throw new BackendException("SERVICE_UNAVAILABLE"); }
    }

    // QR never creates a user/provider identity and never marks an opaque envelope as decryption proof.
    public async Task<VerifyResponse> CreateQrSessionAsync(
        QrApprover approver, Guid sessionId, QrInitialization initialization, byte[] thumbprint,
        IPAddress? ipAddress, CancellationToken cancellationToken)
    {
        var refresh = RefreshTokenService.Create(approver.UserId, sessionId);
        var created = await ExecuteIdentityAsync(ct => _sessions.CreateAsync(approver.UserId, sessionId, initialization.DeviceId.ToString("D"),
            RefreshTokenService.Hash(refresh), thumbprint, initialization.Language, "qr", ipAddress, _refreshTtl,
            ct, approver), cancellationToken);
        if (created is null) throw new BackendException("FORBIDDEN");
        return new VerifyResponse(CreateTokenResponse(created.Session, refresh), null);
    }

    // Refresh access token
    public async Task<AuthTokensResponse> RefreshAsync(
        RefreshRequest request,
        string? proof,
        string targetUri,
        CancellationToken cancellationToken = default)
    {
        if (!RefreshTokenService.TryReadRoute(request.RefreshToken, out var userId, out var sessionId))
        {
            throw new BackendException("AUTH_INVALID_REFRESH_TOKEN");
        }

        var thumbprint = await ValidateProofAsync(proof, targetUri, cancellationToken);

        var replacement = request.RenewSession ? RefreshTokenService.Create(userId, sessionId) : null;
        var session = await ExecuteIdentityAsync(ct => _sessions.RefreshAsync(
            request.RefreshToken, thumbprint, ct, replacement, _refreshTtl), cancellationToken);

        if (session is null)
        {
            throw new BackendException("AUTH_INVALID_REFRESH_TOKEN");
        }

        return CreateTokenResponse(session, replacement ?? request.RefreshToken);
    }

    // Create the initial encrypted recovery key
    public async Task<RecoveryKeyResponse> CreateRecoveryKeyAsync(
        Guid userId,
        Guid sessionId,
        RecoveryKeyPayload payload,
        CancellationToken cancellationToken = default,
        byte[]? expectedThumbprint = null)
    {
        ValidateRecoveryPayload(payload);
        var result = await ExecuteIdentityAsync(ct => _recoveryKeys.CreateAsync(userId, sessionId,
            new(payload.Salt, payload.EncryptedMasterKey, payload.Nonce, payload.Tag), ct, expectedThumbprint), cancellationToken);

        return result switch
        {
            RecoveryKeyCreateResult.Success => new RecoveryKeyResponse(true),
            RecoveryKeyCreateResult.AlreadyExists => throw new BackendException("RECOVERY_KEY_ALREADY_EXISTS"),
            RecoveryKeyCreateResult.InvalidSession => throw new BackendException("UNAUTHORIZED"),
            _ => throw new InvalidOperationException("Unexpected recovery key creation result.")
        };
    }

    public async Task<RecoveryKeyPayload> GetRecoveryKeyAsync(ProviderLinkSession identity, CancellationToken ct)
    {
        var entry = await ExecuteIdentityAsync(token => _recoveryKeys.GetAuthorizedAsync(identity, token), ct);
        return new(entry.Salt, entry.EncryptedMasterKey, entry.Nonce, entry.Tag);
    }

    public async Task<RecoveryKeyResponse> UpdateRecoveryKeyAsync(ProviderLinkSession identity, RecoveryKeyPayload payload, CancellationToken ct)
    {
        ValidateRecoveryPayload(payload);
        await ExecuteIdentityAsync(token => _recoveryKeys.UpdateAuthorizedAsync(identity,
            new(payload.Salt, payload.EncryptedMasterKey, payload.Nonce, payload.Tag), token), ct);
        return new(true);
    }

    private static void ValidateRecoveryPayload(RecoveryKeyPayload payload)
    {
        if (payload.Salt is not { Length: 16 } ||
            payload.EncryptedMasterKey is not { Length: 32 } ||
            payload.Nonce is not { Length: 12 } ||
            payload.Tag is not { Length: 16 })
        {
            throw new BackendException("VALIDATION_ERROR");
        }

    }

    private static async Task<T> ExecuteIdentityAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try { return await operation(timeout.Token); }
        catch (Exception e) when (InfrastructureFailure.IsTemporary(e, ct))
        { throw new BackendException("SERVICE_UNAVAILABLE"); }
    }

    public Task<ProfileResponse> GetProfileAsync(ProviderLinkSession identity, CancellationToken cancellationToken = default) =>
        ExecuteIdentityAsync(ct => _users.GetProfileAsync(identity, ct), cancellationToken);

    // Revoke current session
    public async Task LogoutAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        await ExecuteIdentityAsync(ct => _sessions.RevokeAsync(userId, sessionId, ct), cancellationToken);
    }

    // Resolve an existing user or finish account creation
    private async Task<IdentityUser> ResolveUserAsync(
        UserDirectoryEntry entry,
        string? phone,
        CancellationToken cancellationToken,
        string? name = null,
        string? image = null)
    {
        if (entry.Status == "pending")
        {
            var createdUser = await _users.EnsureCreatedAsync(entry, phone, cancellationToken, name, image);

            if (createdUser.IsBlocked)
            {
                throw new BackendException("AUTH_USER_BLOCKED");
            }

            await _directory.ActivateAsync(
                entry.UserId,
                entry.PublicId,
                cancellationToken);

            return createdUser;
        }

        if (entry.Status != "active")
        {
            throw new InvalidOperationException("Unexpected directory status.");
        }

        var user = await _users.FindByIdAsync(entry.UserId, cancellationToken);

        if (user is null || user.PublicId != entry.PublicId)
        {
            throw new InvalidOperationException("User directory and shard data mismatch.");
        }

        return user;
    }

    private async Task<VerifyResponse> CreateSessionAsync(
        IdentityUser user,
        string deviceId,
        string language,
        byte[] thumbprint,
        string provider,
        IPAddress? ipAddress,
        CancellationToken cancellationToken)
    {
        var sessionId = Guid.CreateVersion7();

        var refreshToken = RefreshTokenService.Create(
            user.UserId, sessionId);

        var refreshHash = RefreshTokenService.Hash(refreshToken);

        var result = await ExecuteIdentityAsync(ct => _sessions.CreateAsync(
            user.UserId,
            sessionId,
            deviceId,
            refreshHash,
            thumbprint,
            language,
            provider,
            ipAddress,
            _refreshTtl,
            ct), cancellationToken);

        if (result is null)
        {
            throw new BackendException("FORBIDDEN");
        }

        var tokens = CreateTokenResponse(
            result.Session, refreshToken);

        var entry = result.RecoveryKey;

        RecoveryKeyPayload? recoveryKey = entry is null
            ? null
            : new RecoveryKeyPayload(
                entry.Salt,
                entry.EncryptedMasterKey,
                entry.Nonce,
                entry.Tag);

        return new VerifyResponse(tokens, recoveryKey);
    }

    private AuthTokensResponse CreateTokenResponse(
        SessionEntry session,
        string refreshToken)
    {
        var accessToken = _accessTokens.Create(
            session.UserId,
            session.SessionId,
            session.Language,
            session.AuthKeyThumbprint,
            session.ExpiresAt);

        return new AuthTokensResponse(
            accessToken,
            refreshToken,
            "DPoP",
            session.UserId,
            session.SessionId,
            session.ExpiresAt);
    }

    private async Task<byte[]> ValidateProofAsync(
        string? proof,
        string targetUri,
        CancellationToken cancellationToken)
    {
        var thumbprint = await ExecuteRedisAsync(ct =>
            _dpop.ValidateForTokenEndpointAsync(proof, "POST", targetUri).WaitAsync(ct), cancellationToken);

        return thumbprint ?? throw new BackendException("AUTH_INVALID_DPOP_PROOF");
    }

    private static void EnsureVerified(VerificationResult result)
    {
        switch (result)
        {
            case VerificationResult.Success:
                return;

            case VerificationResult.InvalidCode:
                throw new BackendException("AUTH_INVALID_CODE");

            case VerificationResult.Expired:
                throw new BackendException("AUTH_CODE_EXPIRED");

            case VerificationResult.AttemptsExceeded:
                throw new BackendException("AUTH_ATTEMPTS_EXCEEDED");

            default:
                throw new InvalidOperationException("Unexpected verification result.");
        }
    }

    private void EnsureVerificationAvailable()
    {
        if (!_isDevelopment || _verificationMode is not ("fixed" or "console"))
        {
            throw new BackendException("SERVICE_UNAVAILABLE");
        }
    }

    private static async Task<T> ExecuteRedisAsync<T>(
        Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            return await operation(timeout.Token).WaitAsync(timeout.Token);
        }
        catch (Exception e) when (InfrastructureFailure.IsTemporary(e, cancellationToken))
        {
            throw new BackendException("SERVICE_UNAVAILABLE");
        }
    }
}
