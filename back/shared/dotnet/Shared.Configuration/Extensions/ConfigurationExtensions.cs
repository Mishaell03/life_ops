using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shared.Configuration.Options;

namespace Shared.Configuration.Extensions;

public static class ConfigurationExtensions
{
    public static IServiceCollection AddDatabaseConfiguration(
        this IServiceCollection services,
        IConfiguration configuration,
        string databaseName,
        string? connectionKey = null)
    {
        var registrationKey = connectionKey ?? databaseName;
        var prefix = registrationKey.ToUpperInvariant();

        T Read<T>(string key, T defaultValue) where T : struct
        {
            return configuration.GetValue<T?>($"{prefix}_{key}")
                   ?? configuration.GetValue($"DB_{key}", defaultValue);
        }

        services.AddOptions<DatabaseOptions>(registrationKey)
            .Configure(options =>
            {
                options.Host = configuration[$"{prefix}_HOST"]
                               ?? (registrationKey == databaseName ? configuration["DB_HOST"] : null)
                               ?? string.Empty;
                options.Port = Read("PORT", 5432);

                options.Name = databaseName;
                options.UserName = configuration[$"{prefix}_USER"]
                                   ?? configuration["DB_USER"]
                                   ?? string.Empty;
                options.Password = configuration[$"{prefix}_PASSWORD"]
                                   ?? configuration["DB_PASSWORD"]
                                   ?? string.Empty;

                // Connection pool
                options.MinPoolSize = Read("MIN_POOL_SIZE", 0);
                options.MaxPoolSize = Read("MAX_POOL_SIZE", 20);

                // Timeouts
                options.ConnectionTimeout = Read("CONNECTION_TIMEOUT", 5);
                options.CommandTimeout = Read("COMMAND_TIMEOUT", 30);

                // Connection lifecycle
                options.ConnectionIdleLifetime = Read("CONNECTION_IDLE_LIFETIME", 300);
                options.ConnectionLifetime = Read("CONNECTION_LIFETIME", 3600);

                // Load balancing
                options.LoadBalanceHosts = Read("LOAD_BALANCE_HOSTS", true);
                options.HostRecheckSeconds = Read("HOST_RECHECK_SECONDS", 10);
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

    public static IServiceCollection AddShardingConfiguration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<ShardingOptions>()
            .Configure(options =>
            {
                options.RefreshInterval = configuration.GetValue("SHARDING_REFRESH_INTERVAL", options.RefreshInterval);
                options.MaxMapAge = configuration.GetValue("SHARDING_MAX_MAP_AGE", options.MaxMapAge);
            })
            .Validate(options => options.RefreshInterval > 0, "Invalid shard map refresh interval.")
            .Validate(options => options.MaxMapAge > options.RefreshInterval, "Shard map maximum age must exceed refresh interval.")
            .ValidateOnStart();

        return services;
    }
}