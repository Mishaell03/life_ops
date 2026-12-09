using Shared.Configuration;
using Shared.Configuration.Extensions;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.GeoIp;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Logging.Models;
using Shared.Web.Extensions;
using Microsoft.AspNetCore.Localization;
using Shared.Web.Middleware;
using Shared.Infrastructure.Errors;

EnvLoader.Load("AuthService");

var builder = WebApplication.CreateBuilder(args);

// Configuration
builder.Services.AddDatabaseConfiguration(builder.Configuration, "platform_db");
builder.Services.AddDatabaseConfiguration(builder.Configuration, "identity_directory_db");
builder.Services.AddDatabaseConfiguration(builder.Configuration, "events_db");

builder.Services.AddShardingConfiguration(builder.Configuration);

builder.Services.AddRedisConfiguration(builder.Configuration);

builder.Services.AddTrustedProxies(builder.Configuration);
builder.Services.AddGeoIpConfiguration(builder.Configuration);

// Identity shards
var identityShards = builder.Configuration["IDENTITY_SHARDS"]?
    .Split(
        ',',
        StringSplitOptions.RemoveEmptyEntries |
        StringSplitOptions.TrimEntries)
    .Select(key => key.ToLowerInvariant())
    .Distinct()
    .ToArray()
    ?? [];

if (identityShards.Length == 0)
{
    throw new InvalidOperationException("IDENTITY_SHARDS is required.");
}

foreach (var connectionKey in identityShards)
{
    builder.Services.AddDatabaseConfiguration(
        builder.Configuration,
        "identity_db",
        connectionKey);
    builder.Services.AddPostgres(connectionKey);
}

// Infra
builder.Services.AddPostgres("platform_db");
builder.Services.AddPostgres("identity_directory_db");
builder.Services.AddPostgres("events_db");
builder.Services.AddPostgresSharding("identity");
builder.Services.AddRedis();
builder.Services.AddGeoIp();
builder.Services.AddEventLogging("AuthService", builder.Configuration["INSTANCE_ID"]);
builder.Services.AddErrorCatalog();

// Services
builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Logging
builder.Logging.ClearProviders();

if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddSimpleConsole(options =>
    {
        options.SingleLine = true;
        options.TimestampFormat = "HH:mm:ss ";
        options.IncludeScopes = true;
    });
}
else
{
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "O";
    });
}

var app = builder.Build();

// Initialize GeoIP databases
app.Services.GetRequiredService<IGeoIpService>();

// HTTP pipeline
app.UseForwardedHeaders();

var localizationOptions = new RequestLocalizationOptions()
    .SetDefaultCulture("en")
    .AddSupportedCultures("en", "ru")
    .AddSupportedUICultures("en", "ru");

localizationOptions.RequestCultureProviders =
[
    new CustomRequestCultureProvider(context =>
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return Task.FromResult<ProviderCultureResult?>(null);
        }

        var language = context.User.FindFirst("lang")?.Value;

        if (language is not ("ru" or "en"))
        {
            return Task.FromResult<ProviderCultureResult?>(null);
        }

        return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(language));
    }),
    new AcceptLanguageHeaderRequestCultureProvider()
];

app.UseRequestLocalization(localizationOptions);

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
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

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();