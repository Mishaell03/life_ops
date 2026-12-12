namespace AuthService.Repositories;

public sealed record SessionEntry(
    Guid SessionId,
    Guid UserId,
    string Language,
    DateTime ExpiresAt,
    byte[] AuthKeyThumbprint,
    bool IsVerified
);