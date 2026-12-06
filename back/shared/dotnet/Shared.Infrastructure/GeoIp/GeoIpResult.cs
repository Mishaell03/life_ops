namespace Shared.Infrastructure.GeoIp;

public sealed record GeoIpResult(
    string? CountryCode = null,
    bool? IsVpn = null,
    bool? IsProxy = null,
    bool? IsTor = null,
    bool? IsHosting = null
);