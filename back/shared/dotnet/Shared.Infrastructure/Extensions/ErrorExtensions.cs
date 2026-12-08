using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Errors;
using Shared.Infrastructure.PostgreSQL;

namespace Shared.Infrastructure.Extensions;

public static class ErrorExtensions
{
    public static IServiceCollection AddErrorCatalog(
        this IServiceCollection services)
    {
        services.AddSingleton<IErrorCatalog>(provider =>
        {
            var postgres = provider.GetRequiredKeyedService<IPostgresConnectionProvider>("platform_db");

            return new ErrorCatalog(postgres);
        });

        return services;
    }
}