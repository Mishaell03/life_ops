using Microsoft.Extensions.Logging;

namespace Shared.Infrastructure.Extensions;

public static class LoggingExtensions
{
    public static ILoggingBuilder AddLifeOpsLogging(
        this ILoggingBuilder logging)
    {
        logging.ClearProviders();

        logging.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
            options.UseUtcTimestamp = true;
        });

        logging.AddFilter("Npgsql", LogLevel.Warning);
        logging.AddFilter("Npgsql.Command", LogLevel.Warning);
        logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Information);

        return logging;
    }
}