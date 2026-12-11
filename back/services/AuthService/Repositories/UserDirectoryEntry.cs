namespace AuthService.Repositories;

public sealed record UserDirectoryEntry(
    Guid UserId,
    long PublicId,
    string Status
);