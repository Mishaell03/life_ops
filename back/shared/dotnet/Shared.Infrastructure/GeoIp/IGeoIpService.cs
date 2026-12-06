using System.Net;

namespace Shared.Infrastructure.GeoIp;

public interface IGeoIpService
{
    GeoIpResult Resolve(IPAddress? ip);
}