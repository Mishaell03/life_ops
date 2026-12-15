using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record YandexAuthorizationRequest(
    [Required]
    [property: JsonPropertyName("device_id")]
    Guid DeviceId,

    [Required, RegularExpression("^(android|ios|web|windows|linux|macos)$")]
    [property: JsonPropertyName("platform")]
    string Platform,

    [Required, RegularExpression("^(ru|en)$")]
    [property: JsonPropertyName("language")]
    string Language,

    [RegularExpression("^(login|link)$")]
    [property: JsonPropertyName("intent")]
    string Intent = "login"
);
