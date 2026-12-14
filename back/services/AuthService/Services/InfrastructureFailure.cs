using Npgsql;
using Shared.Infrastructure.Extensions;
using StackExchange.Redis;

namespace AuthService.Services;

internal static class InfrastructureFailure
{
    // Permission, schema, constraint and programming errors must remain server errors, not availability signals.
    internal static bool IsTemporary(Exception error, CancellationToken caller) =>
        !caller.IsCancellationRequested && (error is ShardRoutingException or TimeoutException or
            RedisConnectionException or RedisTimeoutException || error is NpgsqlException { IsTransient: true } ||
            error is OperationCanceledException);
}
