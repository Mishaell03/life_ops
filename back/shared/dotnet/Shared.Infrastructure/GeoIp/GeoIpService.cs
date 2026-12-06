using System.Net;
using MaxMind.Db;
using MaxMind.GeoIP2;
using Microsoft.Extensions.Options;
using Shared.Configuration.Options;

namespace Shared.Infrastructure.GeoIp;

public sealed class GeoIpService : IGeoIpService, IDisposable
{
    private readonly DatabaseReader? _countryReader;
    private readonly DatabaseReader? _anonymousReader;

    public GeoIpService(IOptions<GeoIpOptions> options)
    {
        var config = options.Value;

        var mode = config.LoadInMemory
            ? FileAccessMode.Memory
            : FileAccessMode.MemoryMapped;

        _countryReader = OpenDatabase(config.CountryDbPath, mode);

        try
        {
            _anonymousReader = OpenDatabase(config.AnonymousDbPath, mode);
        }
        catch
        {
            _countryReader?.Dispose();
            throw;
        }
    }

    public GeoIpResult Resolve(IPAddress? ip)
    {
        if (ip is null)
            return new GeoIpResult();
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip))
            return new GeoIpResult();

        string? countryCode = null;

        if (_countryReader is not null &&
            _countryReader.TryCountry(ip, out var country))
        {
            countryCode = country.Country.IsoCode;
        }

        if (_anonymousReader is null)
        {
            return new GeoIpResult(CountryCode: countryCode);
        }

        if (!_anonymousReader.TryAnonymousIP(ip, out var anonymous))
        {
            if (countryCode is null)
                return new GeoIpResult();

            return new GeoIpResult(
                CountryCode: countryCode,
                IsVpn: false,
                IsProxy: false,
                IsTor: false,
                IsHosting: false);
        }

        return new GeoIpResult(
            CountryCode: countryCode,
            IsVpn: anonymous.IsAnonymousVpn,
            IsProxy: anonymous.IsPublicProxy || anonymous.IsResidentialProxy,
            IsTor: anonymous.IsTorExitNode,
            IsHosting: anonymous.IsHostingProvider);
    }

    private static DatabaseReader? OpenDatabase(
        string path,
        FileAccessMode mode)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        return new DatabaseReader(ResolvePath(path), mode);
    }

    private static string ResolvePath(string path)
    {
        if (Path.IsPathRooted(path))
            return path;

        DirectoryInfo? directory = new(Directory.GetCurrentDirectory());

        while (directory is not null)
        {
            var candidate = Path.GetFullPath(Path.Combine(directory.FullName, path));
            if (File.Exists(candidate))
                return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException($"GeoIP database not found: {path}", path);
    }

    public void Dispose()
    {
        _countryReader?.Dispose();
        _anonymousReader?.Dispose();
    }
}