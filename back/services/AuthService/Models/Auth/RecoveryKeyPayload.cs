using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record RecoveryKeyPayload(
    [Required]
    [property: JsonPropertyName("salt")]
    byte[] Salt,

    [Required]
    [property: JsonPropertyName("encrypted_master_key")]
    byte[] EncryptedMasterKey,

    [Required]
    [property: JsonPropertyName("nonce")]
    byte[] Nonce,

    [Required]
    [property: JsonPropertyName("tag")]
    byte[] Tag
);