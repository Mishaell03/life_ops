namespace Shared.Infrastructure.Errors;

public sealed class BackendException(string code) : Exception(code)
{
    public string Code { get; } = code;
}