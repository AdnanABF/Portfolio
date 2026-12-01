using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;
using Portfolio.API.Infrastructure.Email;
using Portfolio.API.Infrastructure.Extensions;
using Portfolio.API.Infrastructure.Logging;
using Portfolio.API.Infrastructure.Visitors;

namespace Portfolio.API.Features.Telemetry;

public class CvDownloadService : ICvDownloadService
{
    private const string NotificationSenderName = "Portfolio";

    private readonly AppDbContext _context;
    private readonly IActivityLogger _activityLogger;
    private readonly ISystemLogWriter _systemLog;
    private readonly IMemoryCache _cache;
    private readonly IEmailSender _emailSender;
    private readonly IClientDetailsReader _clients;
    private readonly CvDownloadLimiter _limiter;
    private readonly ResendOptions _emailOptions;
    private readonly CvDownloadOptions _options;
    private readonly ILogger<CvDownloadService> _logger;

    public CvDownloadService(
        AppDbContext context,
        IActivityLogger activityLogger,
        ISystemLogWriter systemLog,
        IMemoryCache cache,
        IEmailSender emailSender,
        IClientDetailsReader clients,
        CvDownloadLimiter limiter,
        IOptions<ResendOptions> emailOptions,
        IOptions<CvDownloadOptions> options,
        ILogger<CvDownloadService> logger)
    {
        _context = context;
        _activityLogger = activityLogger;
        _systemLog = systemLog;
        _cache = cache;
        _emailSender = emailSender;
        _clients = clients;
        _limiter = limiter;
        _emailOptions = emailOptions.Value;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<bool> RecordAsync(Guid fileId, string fileName, HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        var request = httpContext.Request;
        if (httpContext.User.IsAdmin()) return true;

        // A PDF viewer fetches a large file in pieces; only the first piece is the download.
        var range = request.Headers.Range.ToString();
        if (!string.IsNullOrEmpty(range) && !range.StartsWith("bytes=0", StringComparison.Ordinal)) return true;

        try
        {
            var client = _clients.Read(httpContext);
            var person = $"{client.IpAddress}|{client.UserAgent}";

            if (!_limiter.TryAcquire(client.IpAddress, client.UserAgent))
            {
                await NoteThrottledAsync(client, fileId, fileName, httpContext);
                return false;
            }

            if (_options.DuplicateWindowSeconds > 0)
            {
                var duplicateKey = $"cv-download:{person}:{fileId}";
                if (_cache.TryGetValue(duplicateKey, out _)) return true;
                _cache.Set(duplicateKey, true, TimeSpan.FromSeconds(_options.DuplicateWindowSeconds));
            }

            await SaveAsync(fileId, fileName, person, client, httpContext, cancellationToken);
        }
        catch (Exception ex)
        {
            // Counting a download must never stop the visitor from getting the file.
            _logger.LogWarning(ex, "Could not record a CV download.");
        }

        return true;
    }

    private async Task SaveAsync(Guid fileId, string fileName, string person, ClientDetails client, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var request = httpContext.Request;
        var source = CvDownloadClassifier.NormalizeSource(request.Query["via"]);
        var referrer = Referrers.Clean(request.Headers.Referer.ToString());

        var download = new CvDownload
        {
            Referrer = string.IsNullOrEmpty(referrer) ? "direct" : referrer,
            CountryCode = Cut(client.Location.CountryCode, 10),
            Region = Cut(client.Location.Region, 100),
            City = Cut(client.Location.City, 100),
            IpAddress = Cut(client.IpAddress, 50),
            Label = CvDownloadClassifier.Classify(client.UserAgent, source),
            UserAgent = Cut(client.UserAgent, 500),
            Source = source,
            Browser = client.Browser,
            BrowserVersion = client.BrowserVersion,
            Os = client.Os,
            DeviceType = client.DeviceType,
            DeviceModel = client.DeviceModel,
            Timestamp = DateTime.UtcNow
        };

        var alertsSentToday = download.Label == CvDownloadLabels.LikelyHuman
            ? await DecideAlertAsync(download, person, cancellationToken)
            : 0;

        await _context.CvDownloads.AddAsync(download, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        var isBot = download.Label == CvDownloadLabels.Bot;
        var place = ClientDetails.Place(download.City, download.Region, client.Location.CountryName);
        await _activityLogger.LogAsync(
            isBot ? "CV_DOWNLOAD_BOT" : "CV_DOWNLOAD",
            "Media",
            fileId.ToString(),
            Summary(download, fileName),
            JsonSerializer.Serialize(new
            {
                label = download.Label,
                source = download.Source,
                country = download.CountryCode,
                countryName = client.Location.CountryName,
                region = download.Region,
                city = download.City,
                deviceType = download.DeviceType,
                deviceModel = download.DeviceModel,
                browser = JoinNonEmpty(download.Browser, download.BrowserVersion),
                os = download.Os,
                referrer = download.Referrer,
                userAgent = download.UserAgent,
                alertSent = download.AlertSent,
                file = fileName
            }),
            actor: isBot ? "bot" : "visitor");

        _logger.LogInformation(
            "CV download {Label} via {Source} from {IpAddress} ({Place}) on {Device}: {FileName}",
            download.Label, string.IsNullOrEmpty(download.Source) ? "direct" : download.Source, download.IpAddress,
            string.IsNullOrEmpty(place) ? "unknown location" : place, client.DeviceSummary(), fileName);

        if (download.AlertSent) QueueOwnerAlert(download, fileName, alertsSentToday, httpContext);
    }

    /// <summary>
    /// Whether this likely-human download emails the owner: not when alerts are off or not configured, not when this
    /// person already caused one in the last few minutes, and not past today's limit. Marks the row when it does.
    /// </summary>
    /// <returns>How many alerts today includes this one (for the email's footer), or 0 when none is sent.</returns>
    private async Task<int> DecideAlertAsync(CvDownload download, string person, CancellationToken cancellationToken)
    {
        if (_options.AlertDailyLimit <= 0) return 0;
        if (string.IsNullOrWhiteSpace(_emailOptions.OwnerEmail) || string.IsNullOrWhiteSpace(_emailOptions.NotifyFromAddress))
        {
            _logger.LogWarning("CV download alert skipped: Resend OwnerEmail or NotifyFromAddress is not set.");
            return 0;
        }

        var repeatKey = $"cv-alert:{person}";
        if (_options.AlertRepeatMinutes > 0 && _cache.TryGetValue(repeatKey, out _)) return 0;

        // Counted from the table, so the limit holds across restarts and counts only emails really sent.
        var since = DateTime.UtcNow.Date;
        var sentToday = await _context.CvDownloads.AsNoTracking()
            .CountAsync(d => d.AlertSent && d.Timestamp >= since, cancellationToken);
        if (sentToday >= _options.AlertDailyLimit) return 0;

        if (_options.AlertRepeatMinutes > 0) _cache.Set(repeatKey, true, TimeSpan.FromMinutes(_options.AlertRepeatMinutes));
        download.AlertSent = true;
        return sentToday + 1;
    }

    /// <summary>
    /// A visitor over the limit gets 429. The first refusal from an address in a window is written to the activity log,
    /// the system log and the console; later ones are not. It is noted per address, not per browser, so a script that
    /// changes its User-Agent on every request cannot flood the logs. Two people refused on one network give one note.
    /// </summary>
    private async Task NoteThrottledAsync(ClientDetails client, Guid fileId, string fileName, HttpContext httpContext)
    {
        var noteKey = $"cv-throttled:{client.IpAddress}";
        if (_cache.TryGetValue(noteKey, out _)) return;
        _cache.Set(noteKey, true, TimeSpan.FromMinutes(Math.Max(1, _options.PersonWindowMinutes)));

        var place = ClientDetails.Place(client.Location.City, client.Location.Region, client.Location.CountryName);
        var who = $"{client.IpAddress}{(string.IsNullOrEmpty(place) ? "" : $" ({place})")} on {client.DeviceSummary()}";

        _logger.LogWarning("CV download limit reached by {Who}: {FileName}", who, fileName);
        await _systemLog.WarnAsync(
            $"CV download limit reached by {who}. Further downloads get 429 until the limit resets.",
            httpContext.Request.Path, httpContext.Request.Method, StatusCodes.Status429TooManyRequests, client.IpAddress);
        await _activityLogger.LogAsync(
            "CV_DOWNLOAD_THROTTLED",
            "Media",
            fileId.ToString(),
            $"CV download limit reached; later downloads are refused for a while ({fileName}).",
            JsonSerializer.Serialize(new
            {
                label = CvDownloadClassifier.Classify(client.UserAgent, CvDownloadClassifier.NormalizeSource(httpContext.Request.Query["via"])),
                country = client.Location.CountryCode,
                countryName = client.Location.CountryName,
                region = client.Location.Region,
                city = client.Location.City,
                deviceType = client.DeviceType,
                deviceModel = client.DeviceModel,
                browser = JoinNonEmpty(client.Browser, client.BrowserVersion),
                os = client.Os,
                userAgent = client.UserAgent,
                file = fileName
            }),
            actor: client.IsAutomated ? "bot" : "visitor");
    }

    private static string Summary(CvDownload download, string fileName) => download.Label switch
    {
        CvDownloadLabels.Bot => string.IsNullOrWhiteSpace(download.UserAgent)
            ? $"CV fetched by a client with no User-Agent ({fileName})."
            : $"CV fetched by a bot or script ({fileName}).",
        CvDownloadLabels.LikelyHuman => download.Source == "command-palette"
            ? $"CV downloaded from the quick menu ({fileName})."
            : $"CV downloaded from the home page button ({fileName}).",
        _ => $"CV opened directly, not from a button on the site ({fileName})."
    };

    /// <summary>Sends the owner's alert once the file has gone out, so the download is not held up by the email provider.</summary>
    private void QueueOwnerAlert(CvDownload download, string fileName, int sentToday, HttpContext httpContext)
    {
        var content = CvDownloadEmailTemplates.OwnerAlert(download, fileName, sentToday, _options.AlertDailyLimit);
        var message = new EmailMessage(
            From: $"{NotificationSenderName} <{_emailOptions.NotifyFromAddress}>",
            To: _emailOptions.OwnerEmail,
            Subject: _emailOptions.SubjectPrefix + content.Subject,
            Html: content.Html,
            Text: content.Text,
            IdempotencyKey: $"cv-download-{download.Id}");
        var path = httpContext.Request.Path.ToString();
        var method = httpContext.Request.Method;

        httpContext.Response.OnCompleted(async () =>
        {
            try
            {
                // No request token: the visitor already has the file, and the email client has its own timeout.
                await _emailSender.SendAsync(message, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not send the CV download alert for {DownloadId}.", download.Id);
                await _systemLog.WarnAsync($"The CV download alert email could not be sent: {ex.Message}", path, method, null, download.IpAddress);
            }
        });
    }

    private static string JoinNonEmpty(params string[] parts) => string.Join(' ', parts.Where(p => !string.IsNullOrEmpty(p)));

    /// <summary>Keeps a value inside its column: a too long one would make the whole row fail to save.</summary>
    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
