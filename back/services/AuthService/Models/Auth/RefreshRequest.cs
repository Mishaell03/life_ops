using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using AuthService.Tokens;

namespace AuthService.Models.Auth;

public sealed record RefreshRequest(
    [Required]
    [StringLength(RefreshTokenService.TokenLength, MinimumLength = RefreshTokenService.TokenLength)]
    [property: JsonPropertyName("refresh_token")]
    string RefreshToken,

    [property: JsonPropertyName("renew_session")]
    bool RenewSession = false
);
