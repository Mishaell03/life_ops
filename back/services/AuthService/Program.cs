using Shared.Configuration;
using Shared.Configuration.Extensions;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.PostgreSQL;

EnvLoader.Load();

var builder = WebApplication.CreateBuilder(args);

// Configuration
builder.Services.AddDatabaseConfiguration(builder.Configuration, "identity_db");
builder.Services.AddDatabaseConfiguration(builder.Configuration, "events_db");
builder.Services.AddDatabaseConfiguration(builder.Configuration, "platform_db");
builder.Services.AddRedisConfiguration(builder.Configuration);

// Infra
builder.Services.AddPostgres("identity_db");
builder.Services.AddPostgres("events_db");
builder.Services.AddPostgres("platform_db");
builder.Services.AddPostgresSharding("identity");

// Services
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

// HTTP pipeline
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