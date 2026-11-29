namespace Shared.Configuration.Options;

public sealed class RedisOptions
{
    public const string SectionName = "Redis";
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 6379;
    public string Password { get; set; } = string.Empty; 
    public int Database { get; set; } 
}