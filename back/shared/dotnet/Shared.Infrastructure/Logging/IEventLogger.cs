using Shared.Infrastructure.Logging.Models;

namespace Shared.Infrastructure.Logging;

public interface IEventLogger
{
    Task LogUserEventAsync(UserEvent userEvent, CancellationToken cancellationToken = default);
    Task LogServerErrorAsync(ServerError error, CancellationToken cancellationToken = default);
}