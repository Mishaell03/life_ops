namespace AuthService.Repositories;

public sealed record IdentityUser(
    Guid UserId,
    long PublicId,
    bool IsBlocked
);