using System.Globalization;
using System.Net;
using MaxMind.GeoIP2;
using Microsoft.Extensions.Options;

namespace Portfolio.API.Infrastructure.Visitors;

/// <summary>Where an IP address is, as far as the location database knows. Empty parts are unknown.</summary>
public sealed record IpLocation(string CountryCode, string CountryName, string Region, string City)
{
    public static readonly IpLocation Unknown = new("", "", "", "");
}

public interface IIpLocationLookup
{
    IpLocation Lookup(string? ipAddress);
}

/// <summary>Settings for the IP location database, bound from the "GeoIp" configuration section.</summary>
public class GeoIpOptions
{
    public const string SectionName = "GeoIp";

    /// <summary>
    /// The DB-IP "IP to City Lite" file (.mmdb). Empty means "geo/dbip-city-lite.mmdb" inside the uploads folder
    /// (Storage:LocalPath), which is the persistent volume on the server, so the file survives deploys and is not part
    /// of the image. Nothing serves that folder directly: uploads are only reachable through their media records.
    /// </summary>
    public string DatabasePath { get; set; } = "";

    /// <summary>Download the file when it is missing, and a newer one when it is a month old. Off in tests.</summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>The monthly file's address; {0} is the month (DB-IP publishes one file per month, free, no account).</summary>
    public string DownloadUrl { get; set; } = "https://download.db-ip.com/free/dbip-city-lite-{0:yyyy-MM}.mmdb.gz";

    /// <summary>The file's full path: DatabasePath, or the default inside the uploads folder.</summary>
    public static string ResolvePath(GeoIpOptions options, IConfiguration configuration, IHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(options.DatabasePath))
        {
            return Path.IsPathRooted(options.DatabasePath)
                ? options.DatabasePath
                : Path.Combine(environment.ContentRootPath, options.DatabasePath);
        }

        // The same uploads folder MediaService uses.
        var uploads = configuration["Storage:LocalPath"] ?? Path.Combine(environment.ContentRootPath, "uploads");
        return Path.Combine(uploads, "geo", "dbip-city-lite.mmdb");
    }
}

/// <summary>
/// Looks IP addresses up in a local copy of DB-IP's free city database, so no visitor address is sent to another
/// company. The file is opened once and shared. <see cref="GeoIpDatabaseUpdater"/> downloads it and swaps in newer
/// copies through <see cref="Install"/>; until the first copy is there, every location is unknown.
/// </summary>
public sealed class DbIpLocationLookup : IIpLocationLookup, IDisposable
{
    // Lookups share the reader; installing a new file waits for them, closes the old reader and opens the new one.
    // The old file must be closed before it is replaced (Windows refuses to replace a file that is open).
    private readonly ReaderWriterLockSlim _lock = new();
    private readonly ILogger<DbIpLocationLookup> _logger;
    private DatabaseReader? _reader;
    private bool _triedOpen;

    public DbIpLocationLookup(IOptions<GeoIpOptions> options, IConfiguration configuration, IHostEnvironment environment, ILogger<DbIpLocationLookup> logger)
    {
        _logger = logger;
        DatabasePath = GeoIpOptions.ResolvePath(options.Value, configuration, environment);
    }

    /// <summary>Where the database file lives.</summary>
    public string DatabasePath { get; }

    public IpLocation Lookup(string? ipAddress)
    {
        if (!IPAddress.TryParse(ipAddress, out var ip) || IsPrivate(ip)) return IpLocation.Unknown;

        EnsureOpened();
        _lock.EnterReadLock();
        try
        {
            if (_reader == null || !_reader.TryCity(ip, out var city) || city == null) return IpLocation.Unknown;
            var code = city.Country.IsoCode ?? "";
            return new IpLocation(
                code,
                city.Country.Name ?? CountryNames.For(code),
                city.MostSpecificSubdivision.Name ?? "",
                city.City.Name ?? "");
        }
        catch
        {
            // A lookup problem must never stop a request; the visit is just saved without a location.
            return IpLocation.Unknown;
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    /// <summary>
    /// Replaces the database with a downloaded file that has already been checked, and starts using it. The new file
    /// is moved into place, so a lookup never sees a half-written file.
    /// </summary>
    public void Install(string checkedFile)
    {
        _lock.EnterWriteLock();
        try
        {
            _reader?.Dispose();
            _reader = null;
            Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
            File.Move(checkedFile, DatabasePath, overwrite: true);
            _reader = new DatabaseReader(DatabasePath);
            _triedOpen = true;
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    /// <summary>Opens the file on the first lookup. A missing file is reported once; the updater installs it later.</summary>
    private void EnsureOpened()
    {
        if (Volatile.Read(ref _triedOpen)) return;

        _lock.EnterWriteLock();
        try
        {
            if (_triedOpen) return;
            _triedOpen = true;
            if (!File.Exists(DatabasePath))
            {
                _logger.LogWarning("IP location database not found at {Path} yet. Locations stay empty until it is downloaded.", DatabasePath);
                return;
            }
            _reader = new DatabaseReader(DatabasePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "IP location database at {Path} could not be opened. Locations will be empty.", DatabasePath);
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    /// <summary>Local and private addresses (the server itself, Docker networks, a home network) have no location.</summary>
    private static bool IsPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal) return true;
        if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;

        var b = ip.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
    }

    public void Dispose()
    {
        _reader?.Dispose();
        _lock.Dispose();
    }
}

/// <summary>English country names from two-letter codes, for rows that only kept the code.</summary>
public static class CountryNames
{
    public static string For(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != 2) return "";
        try
        {
            return new RegionInfo(code).EnglishName;
        }
        catch (ArgumentException)
        {
            return "";
        }
    }
}
