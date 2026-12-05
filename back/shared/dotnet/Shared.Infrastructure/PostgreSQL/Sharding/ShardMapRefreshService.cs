using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shared.Configuration.Options;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

internal sealed class ShardMapRefreshService : BackgroundService
{
    private readonly IShardMapProvider _provider;
    private readonly ILogger<ShardMapRefreshService> _logger;

    private readonly TimeSpan _refreshInterval;

    public ShardMapRefreshService(
        IShardMapProvider provider,
        ILogger<ShardMapRefreshService> logger,
        IOptions<ShardingOptions> options)
    {
        _provider = provider;
        _logger = logger;
        _refreshInterval = TimeSpan.FromSeconds(options.Value.RefreshInterval);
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
        using var timer = new PeriodicTimer(_refreshInterval);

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