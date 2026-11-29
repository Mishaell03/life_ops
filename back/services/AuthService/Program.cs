using Shared.Configuration;
using Shared.Configuration.Extensions;

EnvLoader.Load();

var builder = WebApplication.CreateBuilder(args);

// Configuration
builder.Services.AddDatabaseConfiguration(builder.Configuration, "core_db");
builder.Services.AddRedisConfiguration(builder.Configuration);

// Services
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

// HTTP pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();