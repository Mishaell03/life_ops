using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record YandexCallbackRequest(
    [Required]
    [property: JsonPropertyName("device_id")]
    Guid DeviceId,

    [Required, RegularExpression("^[A-Za-z0-9_-]{43}$")]
    [property: JsonPropertyName("state")]
    string State,

    [Required, StringLength(2048)]
    [property: JsonPropertyName("code")]
    string Code,

    [RegularExpression("^(login|link)$")]
    [property: JsonPropertyName("intent")]
    string? Intent = null
);
