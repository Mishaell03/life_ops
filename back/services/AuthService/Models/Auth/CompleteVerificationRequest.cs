using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record CompleteVerificationRequest(
    [property: JsonPropertyName("challenge_id")]
    Guid ChallengeId,

    [Required, StringLength(64)]
    [property: JsonPropertyName("phone")]
    string Phone,

    [Required, StringLength(255)]
    [property: JsonPropertyName("device_id")]
    string DeviceId,

    [Required, StringLength(6)]
    [property: JsonPropertyName("code")]
    string Code,

    [Required, RegularExpression("^(ru|en)$")]
    [property: JsonPropertyName("language")]
    string Language
);