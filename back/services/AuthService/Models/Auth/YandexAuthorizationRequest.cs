using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record YandexAuthorizationRequest(
    [Required]
    [property: JsonPropertyName("device_id")]
    Guid DeviceId,

    [Required, StringLength(2048)]
    [property: JsonPropertyName("redirect_uri")]
    string RedirectUri,

    [Required, RegularExpression("^(ru|en)$")]
    [property: JsonPropertyName("language")]
    string Language,

    [RegularExpression("^(login|link)$")]
    [property: JsonPropertyName("intent")]
    string Intent = "login"
);
