using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record DeviceInfoRequest(
    [Required, StringLength(32), RegularExpression("^[A-Za-z0-9_.-]+$")]
    [property: JsonPropertyName("app_version")] string AppVersion,
    [Required, StringLength(32, MinimumLength = 3), RegularExpression("^[A-Za-z0-9_-]+$")]
    [property: JsonPropertyName("device_name")] string DeviceName,
    [Required, RegularExpression("^(android|ios|web|windows|linux|macos)$")]
    [property: JsonPropertyName("platform")] string Platform);

public sealed record SessionBootstrapRequest(
    [Required, StringLength(32), RegularExpression("^[A-Za-z0-9_.-]+$")]
    [property: JsonPropertyName("app_version")] string AppVersion,
    [Required, StringLength(32, MinimumLength = 3), RegularExpression("^[A-Za-z0-9_-]+$")]
    [property: JsonPropertyName("device_name")] string DeviceName);

public sealed record DeviceInfoResponse([property: JsonPropertyName("success")] bool Success);
public sealed record SessionBootstrapResponse(
    [property: JsonPropertyName("is_session_need_update")] bool IsSessionNeedUpdate,
    [property: JsonPropertyName("is_updated")] bool IsUpdated,
    [property: JsonPropertyName("release_notes")] string? ReleaseNotes);
