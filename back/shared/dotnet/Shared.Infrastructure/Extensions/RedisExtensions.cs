using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shared.Configuration.Options;
using StackExchange.Redis;

namespace Shared.Infrastructure.Extensions;

public static class RedisExtensions
{
    public static IServiceCollection AddRedis(this IServiceCollection services)
    {
        services.AddSingleton<IConnectionMultiplexer>(provider =>
        {
            var options = provider
                .GetRequiredService<IOptions<RedisOptions>>()
                .Value;

            var configuration = new ConfigurationOptions
            {
                Password = options.Password,
                DefaultDatabase = options.Database,

                AbortOnConnectFail = false,

                ConnectTimeout = 5000,
                ConnectRetry = 3,
                AsyncTimeout = 5000,
                SyncTimeout = 5000,

                KeepAlive = 60
            };

            configuration.EndPoints.Add(options.Host, options.Port);
            return ConnectionMultiplexer.Connect(configuration);
        });

        services.AddSingleton<IDatabase>(provider =>
        {
            var connection = provider.GetRequiredService<IConnectionMultiplexer>();
            return connection.GetDatabase();
        });

        return services;
    }
}