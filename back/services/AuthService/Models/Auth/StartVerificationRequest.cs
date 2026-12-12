using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record StartVerificationRequest(
    [Required, StringLength(64)]
    [property: JsonPropertyName("phone")]
    string Phone,

    [Required, StringLength(255)]
    [property: JsonPropertyName("device_id")]
    string DeviceId
);