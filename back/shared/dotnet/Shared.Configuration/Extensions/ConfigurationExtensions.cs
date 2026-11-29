using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shared.Configuration.Options;

namespace Shared.Configuration.Extensions;

public static class ConfigurationExtensions
{
    public static IServiceCollection AddDatabaseConfiguration(
        this IServiceCollection services,
        IConfiguration configuration,
        string databaseName)
    {
        services.AddOptions<DatabaseOptions>()
            .Configure(options =>
            {
                options.Host = configuration["DB_HOST"]!;
                options.Port = configuration.GetValue<int>("DB_PORT");
                options.Name = databaseName;
                options.UserName = configuration["POSTGRES_USER"]!;
                options.Password = configuration["POSTGRES_PASSWORD"]!;
            })
            .Validate(options => !string.IsNullOrWhiteSpace(options.Host),
                "Database host is required.")
            .Validate(options => options.Port is > 0 and <= 65535,
                "Invalid database port.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Name),
                "Database name is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.UserName),
                "Database username is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Password),
                "Database password is required.")
            .ValidateOnStart();
        return services;
    }

    public static IServiceCollection AddRedisConfiguration(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddOptions<RedisOptions>()
            .Configure(options =>
            {
                options.Host = configuration["REDIS_HOST"]!;
                options.Port = configuration.GetValue<int>("REDIS_PORT");
                options.Database = configuration.GetValue<int>("REDIS_DB");
                options.Password = configuration["REDIS_PASSWORD"]!;
            }).Validate(options => !string.IsNullOrWhiteSpace(options.Host),
                "Database host is required.")
            .Validate(options => options.Port is > 0 and <= 65535,
                "Invalid database port.")
            .Validate(options => options.Database >= 0,
                "Invalid database id.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Password),
                "Database password is required.")
            .ValidateOnStart();
        return services;
    }
}