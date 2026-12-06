using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.GeoIp;

namespace Shared.Infrastructure.Extensions;

public static class GeoIpExtensions
{
    public static IServiceCollection AddGeoIp(this IServiceCollection services)
    {
        services.AddSingleton<IGeoIpService, GeoIpService>();
        return services;
    }
}