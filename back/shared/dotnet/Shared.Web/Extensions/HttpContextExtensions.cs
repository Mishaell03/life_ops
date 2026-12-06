using System.Net;
using Microsoft.AspNetCore.Http;

namespace Shared.Web.Extensions;

public static class HttpContextExtensions
{
    public static IPAddress? GetClientIp(this HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        return ip?.IsIPv4MappedToIPv6 == true
            ? ip.MapToIPv4()
            : ip;
    }
}