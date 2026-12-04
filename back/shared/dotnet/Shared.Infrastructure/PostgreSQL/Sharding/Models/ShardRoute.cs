namespace Shared.Infrastructure.PostgreSQL.Sharding.Models;

public sealed record ShardRoute(
    short BucketId,
    long ShardId,
    string ConnectionKey,
    long RoutingEpoch,
    bool IsFrozen,
    string ShardStatus
);