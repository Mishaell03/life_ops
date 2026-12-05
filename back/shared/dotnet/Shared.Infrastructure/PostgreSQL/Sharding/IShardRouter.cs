using Npgsql;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

public interface IShardRouter
{
    ShardRoute Resolve(string groupName, Guid entityId);

    Task<T> ExecuteInTransactionAsync<T>(string groupName, Guid entityId,
        Func<NpgsqlConnection, NpgsqlTransaction, CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);
}