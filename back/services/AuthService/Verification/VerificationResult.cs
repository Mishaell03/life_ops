namespace AuthService.Verification;

public enum VerificationResult
{
    Success,
    InvalidCode,
    Expired,
    AttemptsExceeded
}