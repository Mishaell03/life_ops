using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record VerificationResponse(
    [property: JsonPropertyName("challenge_id")]
    Guid ChallengeId,

    [property: JsonPropertyName("expires_in")]
    int ExpiresIn
);