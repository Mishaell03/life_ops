using System.Net;
using AuthService.Controllers;
using AuthService.Repositories;
using AuthService.Services;
using AuthService.Verification;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shared.Infrastructure.Errors;
using Shared.Web.Extensions;
using StackExchange.Redis;
using Shared.Infrastructure.PostgreSQL;
using Shared.Infrastructure.Logging;
using Shared.Web.Middleware;
using AuthService.Extensions;
using Shared.Infrastructure.GeoIp;

namespace AuthService.Tests;

internal static class QrPipeline
{
    // Real MVC + ML-DSA JWT + resource DPoP + WebSocket middleware, without unrelated GeoIP/events infrastructure.
    public static async Task<WebApplication> StartAsync(AuthInfrastructure infra, AuthenticationTests.Context context,
        IConnectionMultiplexer? redis = null, SessionRepository? sessions = null,
        IPostgresConnectionProvider? platform = null, bool productionErrors = false, IEventLogger? eventLogger = null,
        IGeoIpService? geoIp = null)
    {
        redis ??= infra.Redis;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddConfiguration(context.Config);
        builder.Services.AddControllers(options =>
        {
            if (productionErrors) options.Filters.AddService<UserEventFilter>();
        }).AddApplicationPart(typeof(QrAuthController).Assembly);
        builder.Services.AddLifeOpsAuthentication(builder.Configuration);
        builder.Services.AddSingleton(redis);
        builder.Services.AddSingleton(redis.GetDatabase());
        builder.Services.AddSingleton(context.Service);
        builder.Services.AddSingleton(sessions ?? new SessionRepository(infra.Router, context.Config));
        builder.Services.AddSingleton<QrVerificationService>();
        builder.Services.AddSingleton<QrAuthenticationService>();
        builder.Services.AddKeyedSingleton<IPostgresConnectionProvider>("platform_db", platform ?? infra.Platform);
        builder.Services.AddSingleton<AppVersionRepository>();
        builder.Services.AddSingleton<SessionLifecycleService>();
        if (productionErrors)
        {
            builder.Services.AddSingleton<IErrorCatalog>(new ErrorCatalog(platform ?? infra.Platform));
            builder.Services.AddSingleton<IEventLogger>(eventLogger ?? new EventLogger(infra.Events, "AuthService.Tests", "test"));
            builder.Services.AddSingleton<IGeoIpService>(geoIp ?? new NoGeo());
            builder.Services.AddSingleton<UserEventService>();
            builder.Services.AddSingleton<UserEventFilter>();
        }
        var app = builder.Build();
        var ip = new IPAddress(Guid.NewGuid().ToByteArray());
        app.Use(async (http, next) =>
        {
            http.Connection.RemoteIpAddress = ip;
            try { await next(http); }
            catch (BackendException e) when (!http.Response.HasStarted)
            {
                http.Response.StatusCode = e.Code switch
                {
                    "FORBIDDEN" or "AUTH_USER_BLOCKED" => 403, "UNAUTHORIZED" => 401,
                    "CONFLICT" or "RECOVERY_KEY_ALREADY_EXISTS" or "AUTH_REGISTRATION_INCOMPLETE" => 409,
                    "NOT_FOUND" => 404, "VALIDATION_ERROR" => 422,
                    "TOO_MANY_REQUESTS" => 429, "SERVICE_UNAVAILABLE" => 503, _ => 400
                };
                await http.Response.WriteAsJsonAsync(new { error = new { code = e.Code } });
            }
        });
        app.UseWebSockets();
        app.UseRouting();
        app.UseAuthentication();
        if (productionErrors)
        {
            app.UseLifeOpsLocalization();
            app.UseMiddleware<AuthFailureAuditMiddleware>();
            app.UseMiddleware<ExceptionHandlingMiddleware>();
        }
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    private sealed class NoGeo : IGeoIpService
    {
        public GeoIpResult Resolve(IPAddress? ip) => new();
    }
}
