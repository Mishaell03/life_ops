namespace Shared.Infrastructure.Logging.Models;

public sealed record ServerError
{
    public string? TraceId { get; init; }

    public string? ErrorCode { get; init; }
    public string? ExceptionType { get; init; }

    public required string Message { get; init; }
    public string? StackTrace { get; init; }

    public string Severity { get; init; } = "error";

    public string? RequestMethod { get; init; }
    public string? RequestPath { get; init; }
}