namespace Shared.Configuration.Options;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 5432;

    public string Name { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    // Connection pool
    public int MinPoolSize { get; set; } = 0;
    public int MaxPoolSize { get; set; } = 20;

    // Timeouts (seconds)
    public int ConnectionTimeout { get; set; } = 5;
    public int CommandTimeout { get; set; } = 30;

    // Connection lifecycle (seconds)
    public int ConnectionIdleLifetime { get; set; } = 300;
    public int ConnectionLifetime { get; set; } = 3600;

    // Load balancing
    public bool LoadBalanceHosts { get; set; } = true;
    public int HostRecheckSeconds { get; set; } = 10;
}