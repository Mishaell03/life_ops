using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using AuthService.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AuthService.Tests;

public sealed class MigrationInventoryTests
{
    [Fact]
    public async Task LegacyHealthContractWorksWithoutRedisPostgresOrAuthentication()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(HealthController).Assembly);
        await using var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        using var http = app.GetTestClient();
        using var response = await http.GetAsync("/health/users-service");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{\"status\":\"ok\"}", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void EveryLegacyHttpAndWebSocketOperationHasOneAccountedForSecureReplacement()
    {
        var mapping = new Dictionary<string, string>
        {
            ["POST /api/v1/login/tg"] = "POST /auth/telegram",
            ["POST /api/v1/login/qr"] = "GET /auth/qr",
            ["POST /api/v1/login/qr/device-transfer"] = "POST /auth/qr/approve",
            ["POST /api/v1/login/yandex"] = "POST /auth/yandex",
            ["POST /api/v1/login/yandex/callback"] = "POST /auth/yandex/callback",
            ["WEBSOCKET /api/v1/ws/qr"] = "GET /auth/qr",
            ["POST /api/v1/recovery-key"] = "POST /auth/recovery",
            ["GET /api/v1/recovery-key"] = "GET /auth/recovery",
            ["PUT /api/v1/recovery-key"] = "PUT /auth/recovery",
            ["POST /api/v1/session/device"] = "POST /session/device",
            ["POST /api/v1/session/bootstrap"] = "POST /session/bootstrap",
            ["POST /api/v1/session/refresh"] = "POST /auth/refresh",
            ["GET /api/v1/health/users-service"] = "GET /health/users-service"
        };
        var legacy = new List<string>();
        var root = Path.Combine(AuthInfrastructure.BackRoot, "services/users_service/app/api/v1");
        foreach (var (file, prefix) in new[]
        {
            ("routes/auth.py", "/api/v1/login"), ("routes/recovery_key.py", "/api/v1/recovery-key"),
            ("routes/session.py", "/api/v1/session"), ("routes/system.py", "/api/v1/health"), ("ws_routes/auth.py", "/api/v1/ws")
        })
        {
            foreach (Match match in Regex.Matches(File.ReadAllText(Path.Combine(root, file)), "@router\\.(get|post|put|patch|delete|websocket)\\(['\"]([^'\"]*)['\"]"))
                legacy.Add(match.Groups[1].Value.ToUpperInvariant() + " " + prefix + match.Groups[2].Value);
        }
        Assert.Equal(mapping.Keys.Order(), legacy.Order());
        var actual = typeof(AuthController).Assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods().SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()
                .SelectMany(a => a.HttpMethods.Select(method => method + " /" +
                    string.Join('/', new[] { t.GetCustomAttribute<RouteAttribute>()?.Template, a.Template }.Where(s => !string.IsNullOrEmpty(s)))))))
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(mapping.Values, endpoint => Assert.Contains(endpoint, actual));
    }
}
