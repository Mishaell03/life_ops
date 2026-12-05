using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shared.Infrastructure.PostgreSQL;
using Shared.Infrastructure.PostgreSQL.Sharding;

namespace Shared.Infrastructure.Extensions;

public static class ShardingExtensions
{
    public static IServiceCollection AddPostgresSharding(
        this IServiceCollection services,
        params string[] groupNames)
    {
        services.AddSingleton<IShardMapProvider>(provider =>
            new ShardMapProvider(
                provider.GetRequiredKeyedService<IPostgresConnectionProvider>(
                    "platform_db"),
                provider.GetRequiredService<ILogger<ShardMapProvider>>(),
                groupNames,
                provider.GetRequiredService<IHostApplicationLifetime>()
            ));

        services.AddSingleton<IShardDataSourceRegistry, ShardDataSourceRegistry>();
        services.AddSingleton<IShardRouter, ShardRouter>();
        services.AddHostedService<ShardMapRefreshService>();

        return services;
    }
}