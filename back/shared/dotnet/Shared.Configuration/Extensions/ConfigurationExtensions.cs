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
                options.Host = configuration["DB_HOST"] ?? string.Empty;
                options.Port = configuration.GetValue("DB_PORT", 5432);

                options.Name = databaseName;
                options.UserName = configuration["POSTGRES_USER"] ?? string.Empty;
                options.Password = configuration["POSTGRES_PASSWORD"] ?? string.Empty;

                options.MinPoolSize = configuration.GetValue("DB_MIN_POOL_SIZE", 0);
                options.MaxPoolSize = configuration.GetValue("DB_MAX_POOL_SIZE", 20);

                options.ConnectionTimeout = configuration.GetValue("DB_CONNECTION_TIMEOUT", 5);
                options.CommandTimeout = configuration.GetValue("DB_COMMAND_TIMEOUT", 30);

                options.ConnectionIdleLifetime = configuration.GetValue("DB_CONNECTION_IDLE_LIFETIME", 300);
                options.ConnectionLifetime = configuration.GetValue("DB_CONNECTION_LIFETIME", 3600);

                options.LoadBalanceHosts = configuration.GetValue("DB_LOAD_BALANCE_HOSTS", true);
                options.HostRecheckSeconds = configuration.GetValue("DB_HOST_RECHECK_SECONDS", 10);
            })
            .Validate(options => !string.IsNullOrWhiteSpace(options.Host), "Database host is required.")
            .Validate(options => options.Port is > 0 and <= 65535, "Invalid database port.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Name), "Database name is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.UserName), "Database username is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Password), "Database password is required.")
            .Validate(
                options => options.MinPoolSize >= 0 && options.MaxPoolSize > 0 &&
                           options.MaxPoolSize >= options.MinPoolSize, "Invalid database pool size.")
            .Validate(options => options.ConnectionTimeout > 0 && options.CommandTimeout > 0,
                "Invalid database timeout.")
            .Validate(options => options.ConnectionIdleLifetime >= 10 && options.ConnectionLifetime >= 0,
                "Invalid database connection lifetime.")
            .Validate(options => options.HostRecheckSeconds > 0, "Invalid database host recheck interval.")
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