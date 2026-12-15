using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record ProfileResponse(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("phone")] string? Phone,
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email
);
