using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Shared.Configuration.Options;
using Shared.Infrastructure.PostgreSQL;

namespace Shared.Infrastructure.Extensions;

public static class PostgresExtensions
{
    public static IServiceCollection AddPostgres(
        this IServiceCollection services,
        string connectionKey)
    {
        services.AddKeyedSingleton<NpgsqlMultiHostDataSource>(
            connectionKey,
            (provider, key) =>
            {
                var options = provider
                    .GetRequiredService<IOptionsMonitor<DatabaseOptions>>()
                    .Get(connectionKey);

                var connectionString = new NpgsqlConnectionStringBuilder
                {
                    Host = options.Host,
                    Port = options.Port,

                    Database = options.Name,
                    Username = options.UserName,
                    Password = options.Password,

                    Pooling = true,
                    MinPoolSize = options.MinPoolSize,
                    MaxPoolSize = options.MaxPoolSize,

                    Timeout = options.ConnectionTimeout,
                    CommandTimeout = options.CommandTimeout,

                    ConnectionIdleLifetime = options.ConnectionIdleLifetime,
                    ConnectionLifetime = options.ConnectionLifetime,

                    LoadBalanceHosts = options.LoadBalanceHosts,
                    HostRecheckSeconds = options.HostRecheckSeconds
                };

                var builder = new NpgsqlDataSourceBuilder(
                    connectionString.ConnectionString);

                builder.UseLoggerFactory(
                    provider.GetRequiredService<ILoggerFactory>());

                return builder.BuildMultiHost();
            });

        services.AddKeyedSingleton<IPostgresConnectionProvider>(
            connectionKey,
            (provider, key) =>
            {
                var dataSource = provider
                    .GetRequiredKeyedService<NpgsqlMultiHostDataSource>(
                        connectionKey);

                return new PostgresConnectionProvider(dataSource);
            });

        return services;
    }
}