using System.Globalization;
using System.IO.Compression;
using System.Net;
using MaxMind.GeoIP2;
using Microsoft.Extensions.Options;
using Portfolio.API.Infrastructure.Logging;

namespace Portfolio.API.Infrastructure.Visitors;

/// <summary>
/// Keeps the IP location database on the server's uploads volume: downloads it when it is missing, and a newer one
/// once it is a month old (checked at startup and then daily). Runs in the background, so the API starts at once.
/// A download is written to a temporary file and checked before it replaces the current one, so a failed or broken
/// download leaves the working file in place.
/// </summary>
public sealed class GeoIpDatabaseUpdater : BackgroundService
{
    public const string HttpClientName = "geoip";

    /// <summary>DB-IP publishes a new file each month.</summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromDays(1);

    /// <summary>The unpacked file is about 130 MB; anything far larger is not what was expected.</summary>
    private const long MaxFileBytes = 512L * 1024 * 1024;

    private readonly DbIpLocationLookup _database;
    private readonly IHttpClientFactory _httpClients;
    private readonly ISystemLogWriter _systemLog;
    private readonly GeoIpOptions _options;
    private readonly ILogger<GeoIpDatabaseUpdater> _logger;

    public GeoIpDatabaseUpdater(
        DbIpLocationLookup database,
        IHttpClientFactory httpClients,
        ISystemLogWriter systemLog,
        IOptions<GeoIpOptions> options,
        ILogger<GeoIpDatabaseUpdater> logger)
    {
        _database = database;
        _httpClients = httpClients;
        _systemLog = systemLog;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.AutoUpdate) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await UpdateIfStaleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // An exception leaving a background service would stop the whole API; this one only means no update.
                _logger.LogWarning(ex, "Could not update the IP location database.");
            }

            try
            {
                await Task.Delay(CheckEvery, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Downloads and installs a new file when there is none or it is a month old.</summary>
    /// <returns>True when a new file was installed.</returns>
    public async Task<bool> UpdateIfStaleAsync(CancellationToken cancellationToken)
    {
        var path = _database.DatabasePath;
        if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < MaxAge) return false;

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var thisMonth = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        // This month's file may not be published yet on the 1st, so last month's is the fallback.
        foreach (var month in new[] { thisMonth, thisMonth.AddMonths(-1) })
        {
            var url = string.Format(CultureInfo.InvariantCulture, _options.DownloadUrl, month);
            if (await TryDownloadAsync(url, path, cancellationToken)) return true;
        }

        var message = "The IP location database could not be downloaded. Places stay empty, or keep using the previous file, until the next daily try.";
        _logger.LogWarning(message);
        await _systemLog.WarnAsync(message);
        return false;
    }

    private async Task<bool> TryDownloadAsync(string url, string path, CancellationToken cancellationToken)
    {
        var temp = path + ".download";
        try
        {
            using var response = await _httpClients.CreateClient(HttpClientName)
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return false;
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("IP location database download from {Url} failed with {Status}.", url, (int)response.StatusCode);
                return false;
            }

            await using (var body = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var unzipped = new GZipStream(body, CompressionMode.Decompress))
            await using (var file = File.Create(temp))
            {
                await CopyWithLimitAsync(unzipped, file, cancellationToken);
            }

            if (!IsCityDatabase(temp))
            {
                _logger.LogWarning("The file downloaded from {Url} is not a city location database; it was not used.", url);
                return false;
            }

            _database.Install(temp);
            _logger.LogInformation("IP location database updated from {Url}.", url);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "IP location database download from {Url} failed.", url);
            return false;
        }
        finally
        {
            // Gone already when it was installed; removed here when anything went wrong.
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static async Task CopyWithLimitAsync(Stream source, Stream target, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > MaxFileBytes) throw new InvalidDataException("The downloaded location database is larger than expected.");
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }

    /// <summary>Whether the file opens as a location database with city data.</summary>
    private static bool IsCityDatabase(string file)
    {
        try
        {
            using var reader = new DatabaseReader(file);
            return reader.Metadata.DatabaseType.Contains("City", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
