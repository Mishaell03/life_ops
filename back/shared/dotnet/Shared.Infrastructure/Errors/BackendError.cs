namespace Shared.Infrastructure.Errors;

public sealed record BackendError(
    string Code,
    int HttpStatus,
    string Message
);