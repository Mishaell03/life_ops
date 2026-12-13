using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace AuthService.Security;

internal static class ClientNetworkKey
{
    // Only pass Connection.RemoteIpAddress after the trusted forwarded-header middleware.
    public static string Hash(IPAddress? address)
    {
        if (address?.IsIPv4MappedToIPv6 == true) address = address.MapToIPv4();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address?.ToString() ?? "unknown")));
    }
}
