using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record TelegramVerificationRequest(
    [Required]
    [property: JsonPropertyName("device_id")]
    Guid DeviceId,

    [Required, RegularExpression("^[0-9]{4}$")]
    [property: JsonPropertyName("code")]
    string Code,

    [Required, RegularExpression("^(ru|en)$")]
    [property: JsonPropertyName("language")]
    string Language,

    [RegularExpression("^(login|link)$")]
    [property: JsonPropertyName("intent")]
    string Intent = "login"
);
