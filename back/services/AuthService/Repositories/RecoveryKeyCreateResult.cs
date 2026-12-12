namespace AuthService.Repositories;

public enum RecoveryKeyCreateResult
{
    Success,
    AlreadyExists,
    InvalidSession
}