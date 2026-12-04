using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

internal sealed class ShardMapRefreshService : BackgroundService
{
    private readonly IShardMapProvider _provider;
    private readonly ILogger<ShardMapRefreshService> _logger;

    private static readonly TimeSpan RefreshInterval =
        TimeSpan.FromSeconds(10);

    public ShardMapRefreshService(
        IShardMapProvider provider,
        ILogger<ShardMapRefreshService> logger)
    {
        _provider = provider;
        _logger = logger;
    }

    public override async Task StartAsync(
        CancellationToken cancellationToken)
    {
        await _provider.RefreshAsync(cancellationToken);

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RefreshInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await _provider.RefreshAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Failed to refresh shard maps. Keeping the last valid snapshot.");
            }
        }
    }
}