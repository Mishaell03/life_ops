namespace Shared.Configuration.Options;

public sealed class GeoIpOptions
{
    public string CountryDbPath { get; set; } = string.Empty;

    public string AnonymousDbPath { get; set; } = string.Empty;

    public bool LoadInMemory { get; set; } = true;
}