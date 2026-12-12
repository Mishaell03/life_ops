using System.Reflection;
using System.Net.Sockets;
using System.Text.Json;
using AuthService.Verification;
using Microsoft.Extensions.Configuration;
using Shared.Web.Security.DPoP;
using Shared.Infrastructure.Errors;
using StackExchange.Redis;

// Test-only probe: execute the current AuthService implementation, not a copy.
using var document = JsonDocument.Parse(Console.In.ReadToEnd());
var input = document.RootElement;
var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["AUTH_TELEGRAM_HMAC_KEY"] = input.GetProperty("secret").GetString()
}).Build();
if (input.TryGetProperty("socket", out var socket))
{
    var options = new ConfigurationOptions { DefaultDatabase = 1 };
    options.EndPoints.Add(new UnixDomainSocketEndPoint(socket.GetString()!));
    using var redis = await ConnectionMultiplexer.ConnectAsync(options);
    var verifier = new TelegramVerificationService(redis.GetDatabase(), config);
    try
    {
        var telegramId = await verifier.VerifyAsync(
            Guid.Parse(input.GetProperty("device_id").GetString()!),
            input.GetProperty("code").GetString()!,
            Convert.FromBase64String(input.GetProperty("thumbprint").GetString()!));
        Console.WriteLine(JsonSerializer.Serialize(new { telegram_id = telegramId }));
    }
    catch (BackendException exception)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { error = exception.Code }));
    }
    return;
}

var service = new TelegramVerificationService(null!, config);
var key = "auth:tg:device:" + Guid.Parse(input.GetProperty("device_id").GetString()!).ToString("D")
    + ":" + JwkThumbprint.Encode(Convert.FromBase64String(input.GetProperty("thumbprint").GetString()!));
var method = typeof(TelegramVerificationService).GetMethod("HashCode", BindingFlags.NonPublic | BindingFlags.Instance)!;
Console.WriteLine(method.Invoke(service, [key, input.GetProperty("code").GetString()!]));
