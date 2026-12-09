using AuthService.Security;
using AuthService.Verification;
using Shared.Configuration.Extensions;
using Shared.Infrastructure.Extensions;
using Shared.Web.Extensions;

namespace AuthService.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAuthService(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        AddConfiguration(services, configuration);
        AddInfrastructure(services, configuration);
        AddServices(services);

        return services;
    }

    private static void AddConfiguration(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDatabaseConfiguration(configuration, "platform_db");
        services.AddDatabaseConfiguration(configuration, "identity_directory_db");
        services.AddDatabaseConfiguration(configuration, "events_db");

        services.AddShardingConfiguration(configuration);
        services.AddRedisConfiguration(configuration);
        services.AddGeoIpConfiguration(configuration);
        services.AddTrustedProxies(configuration);
    }

    private static void AddInfrastructure(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddPostgres("platform_db");
        services.AddPostgres("identity_directory_db");
        services.AddPostgres("events_db");

        AddIdentityShards(services, configuration);

        services.AddPostgresSharding("identity");
        services.AddRedis();
        services.AddGeoIp();
        services.AddErrorCatalog();

        services.AddEventLogging("AuthService", configuration["INSTANCE_ID"]);
    }

    private static void AddIdentityShards(
        IServiceCollection services,
        IConfiguration configuration)
    {
        var identityShards = configuration["IDENTITY_SHARDS"]?
                                 .Split(
                                     ',',
                                     StringSplitOptions.RemoveEmptyEntries |
                                     StringSplitOptions.TrimEntries)
                                 .Select(key => key.ToLowerInvariant())
                                 .Distinct()
                                 .ToArray()
                             ?? [];

        if (identityShards.Length == 0)
        {
            throw new InvalidOperationException("IDENTITY_SHARDS is required.");
        }

        foreach (var connectionKey in identityShards)
        {
            services.AddDatabaseConfiguration(
                configuration,
                "identity_db",
                connectionKey);

            services.AddPostgres(connectionKey);
        }
    }

    private static void AddServices(IServiceCollection services)
    {
        services.AddSingleton<PhoneSecurity>();
        services.AddSingleton<VerificationRateLimiter>();
        services.AddSingleton<VerificationCodeService>();

        services.AddControllers();
        services.AddOpenApi();
    }
}