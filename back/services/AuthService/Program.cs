using Shared.Configuration;
using Shared.Configuration.Extensions;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.GeoIp;
using Shared.Web.Extensions;

EnvLoader.Load();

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

// Services
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

// Initialize GeoIP databases
app.Services.GetRequiredService<IGeoIpService>();

// HTTP pipeline
app.UseForwardedHeaders();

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