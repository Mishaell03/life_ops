using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record VerifyResponse : AuthTokensResponse
{
    [JsonPropertyName("recovery_key")]
    public RecoveryKeyPayload? RecoveryKey { get; init; }

    public VerifyResponse(
        AuthTokensResponse tokens,
        RecoveryKeyPayload? recoveryKey)
        : base(
            tokens.AccessToken,
            tokens.RefreshToken,
            tokens.TokenType,
            tokens.UserId,
            tokens.SessionId,
            tokens.SessionExpiresAt)
    {
        RecoveryKey = recoveryKey;
    }
}