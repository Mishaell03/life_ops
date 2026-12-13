using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record YandexAuthorizationResponse(
    [property: JsonPropertyName("authorization_url")]
    string AuthorizationUrl,

    [property: JsonPropertyName("expires_in")]
    int ExpiresIn
);
