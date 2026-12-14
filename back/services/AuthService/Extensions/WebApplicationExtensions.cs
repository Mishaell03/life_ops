using AuthService.Repositories;
using AuthService.Security;
using AuthService.Services;
using AuthService.Tokens;
using AuthService.Verification;
using Shared.Infrastructure.GeoIp;
using Shared.Web.Extensions;
using Shared.Web.Middleware;

namespace AuthService.Extensions;

public static class WebApplicationExtensions
{
    public static WebApplication InitializeAuthService(
        this WebApplication app)
    {
        // Initialize and validate services
        app.Services.GetRequiredService<PhoneSecurity>();
        app.Services.GetRequiredService<VerificationCodeService>();
        app.Services.GetRequiredService<TelegramVerificationService>();
        app.Services.GetRequiredService<AccessTokenService>();
        app.Services.GetRequiredService<IGeoIpService>();

        app.Services.GetRequiredService<AuthenticationService>();
        app.Services.GetRequiredService<QrAuthenticationService>();
        if (app.Environment.IsDevelopment())
        {
            // I use it for pasting local test at dev mode 
        }
        return app;
    }

    public static WebApplication ConfigureAuthPipeline(
        this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });

        app.UseAuthentication();
        app.UseLifeOpsLocalization();
        app.UseMiddleware<AuthFailureAuditMiddleware>();
        app.UseMiddleware<ExceptionHandlingMiddleware>();

        if (app.Environment.IsDevelopment())
        {
            ConfigureSwagger(app);
        }

        app.UseAuthorization();
        app.MapControllers();

        return app;
    }

    private static void ConfigureSwagger(WebApplication app)
    {
        app.MapOpenApi();

        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint(
                "/openapi/v1.json",
                "LifeOps AuthService API v1");

            options.RoutePrefix = "swagger";
            options.DocumentTitle = "LifeOps | AuthService";
        });
    }
}
