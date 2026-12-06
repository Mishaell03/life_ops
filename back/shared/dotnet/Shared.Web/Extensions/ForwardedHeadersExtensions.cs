using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Shared.Web.Extensions;

public static class ForwardedHeadersExtensions
{
    public static IServiceCollection AddTrustedProxies(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var proxies = (configuration["TRUSTED_PROXIES"] ?? "")
            .Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries)
            .Select(IPAddress.Parse)
            .Distinct()
            .ToArray();

        var forwardLimit = configuration.GetValue("FORWARDED_LIMIT", 1);

        if (forwardLimit <= 0)
        {
            throw new InvalidOperationException("Invalid forwarded headers limit.");
        }

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.None;

            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();

            if (proxies.Length == 0) return;

            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = forwardLimit;

            foreach (var proxy in proxies)
            {
                options.KnownProxies.Add(proxy);
            }
        });

        return services;
    }
}