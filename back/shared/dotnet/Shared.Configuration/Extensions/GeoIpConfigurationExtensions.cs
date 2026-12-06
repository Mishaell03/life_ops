using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shared.Configuration.Options;

namespace Shared.Configuration.Extensions;

public static class GeoIpConfigurationExtensions
{
    public static IServiceCollection AddGeoIpConfiguration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<GeoIpOptions>(options =>
        {
            options.CountryDbPath = configuration["GEOIP_COUNTRY_DB_PATH"] ?? "";
            options.AnonymousDbPath = configuration["GEOIP_ANONYMOUS_DB_PATH"] ?? "";
            options.LoadInMemory = configuration.GetValue("GEOIP_LOAD_IN_MEMORY", true);
        });

        return services;
    }
}