using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record RecoveryKeyResponse(
    [property: JsonPropertyName("success")]
    bool Success
);