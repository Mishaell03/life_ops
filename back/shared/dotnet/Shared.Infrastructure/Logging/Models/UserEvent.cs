using System.Net;

namespace Shared.Infrastructure.Logging.Models;

public sealed record UserEvent
{
    public Guid? UserId { get; init; }
    public Guid? SessionId { get; init; }

    public required string Event { get; init; }
    public string? ErrorCode { get; init; }
    public string? TraceId { get; init; }

    public short? HttpStatusCode { get; init; }
    public short? WsCloseCode { get; init; }

    public required string RequestMethod { get; init; }
    public required string RequestPath { get; init; }

    public IPAddress? IpAddress { get; init; }
    public string? CountryCode { get; init; }
    public bool? IsProxy { get; init; }

    public string? DeviceId { get; init; }
    public string? Platform { get; init; }
}