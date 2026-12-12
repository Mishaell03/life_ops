using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public record AuthTokensResponse(
    [property: JsonPropertyName("access_token")]
    string AccessToken,

    [property: JsonPropertyName("refresh_token")]
    string RefreshToken,

    [property: JsonPropertyName("token_type")]
    string TokenType,

    [property: JsonPropertyName("user_id")]
    Guid UserId,

    [property: JsonPropertyName("session_id")]
    Guid SessionId,

    [property: JsonPropertyName("session_expires_at")]
    DateTime SessionExpiresAt
);