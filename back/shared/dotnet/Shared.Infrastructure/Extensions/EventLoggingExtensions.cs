using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.PostgreSQL;

namespace Shared.Infrastructure.Extensions;

public static class EventLoggingExtensions
{
    public static IServiceCollection AddEventLogging(
        this IServiceCollection services,
        string serviceName,
        string? instanceId = null)
    {
        var resolvedInstanceId =
            string.IsNullOrWhiteSpace(instanceId)
                ? $"{Environment.MachineName}:{Environment.ProcessId}"
                : instanceId;

        services.AddSingleton<IEventLogger>(provider =>
        {
            var postgres = provider.GetRequiredKeyedService<IPostgresConnectionProvider>("events_db");
            return new EventLogger(postgres, serviceName, resolvedInstanceId);
        });

        return services;
    }
}