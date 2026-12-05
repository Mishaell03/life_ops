using Shared.Infrastructure.PostgreSQL.Sharding.Models;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

public interface IShardMapProvider
{
    ShardMap GetMap(string groupName);

    Task RefreshAsync(CancellationToken cancellationToken = default);
    Task RefreshIfCurrentAsync(ShardMap observedMap, CancellationToken cancellationToken = default);
}