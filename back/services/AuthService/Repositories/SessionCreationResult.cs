namespace AuthService.Repositories;

public sealed record SessionCreationResult(
    SessionEntry Session,
    RecoveryKeyEntry? RecoveryKey
);