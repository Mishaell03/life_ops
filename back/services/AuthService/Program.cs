using AuthService.Extensions;
using Shared.Configuration;
using Shared.Infrastructure.Extensions;

EnvLoader.Load("AuthService");

var builder = WebApplication.CreateBuilder(args);

// Logging
builder.Logging.AddLifeOpsLogging();

// Register services
builder.Services.AddAuthService(builder.Configuration);

var app = builder.Build();

// Initialize services
app.InitializeAuthService();

// Configure HTTP pipeline
app.ConfigureAuthPipeline();

app.Run();