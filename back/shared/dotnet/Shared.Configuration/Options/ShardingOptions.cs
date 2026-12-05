namespace Shared.Configuration.Options;

public sealed class ShardingOptions
{
    // Timeout (seconds)
    public int RefreshInterval { get; set; } = 10;
    public int MaxMapAge { get; set; } = 60;
}