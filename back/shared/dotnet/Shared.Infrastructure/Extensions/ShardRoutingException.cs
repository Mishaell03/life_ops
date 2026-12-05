namespace Shared.Infrastructure.Extensions;

public sealed class ShardRoutingException : Exception
{
    public ShardRoutingException(string message) : base(message)
    {
    }

    public ShardRoutingException(string message, Exception innerException) : base(message, innerException)
    {
    }
}