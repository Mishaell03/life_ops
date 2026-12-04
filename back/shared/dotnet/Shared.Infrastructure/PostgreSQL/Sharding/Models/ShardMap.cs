using System.Collections.Immutable;

namespace Shared.Infrastructure.PostgreSQL.Sharding.Models;

public sealed record ShardMap(
    string GroupName,
    long RoutingVersion,
    DateTimeOffset LoadedAt,
    ImmutableArray<ShardRoute> Routes
)
{
    public ShardRoute Resolve(short bucketId)
    {
        if (bucketId < 0 || bucketId >= Routes.Length)
            throw new ArgumentOutOfRangeException(nameof(bucketId));

        return Routes[bucketId];
    }
}