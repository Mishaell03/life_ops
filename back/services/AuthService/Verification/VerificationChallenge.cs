namespace AuthService.Verification;

public sealed record VerificationChallenge(
    Guid ChallengeId,
    string Code,
    int ExpiresIn
);