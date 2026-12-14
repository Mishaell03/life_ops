namespace AuthService.Models.Auth;

// Current primary/fenced database state, never a JWT cache or a public response.
public sealed record CurrentSession(
    Guid UserId, Guid SessionId, string DeviceId, string Language, string? Platform,
    string? AppVersion, string? DeviceName, bool IsVerified, DateTime ExpiresAt,
    bool NeedsRenewal, bool CanUpdateRecoveryKey);
