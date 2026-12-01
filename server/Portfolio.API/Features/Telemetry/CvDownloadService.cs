using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;
using Portfolio.API.Infrastructure.Email;
using Portfolio.API.Infrastructure.Extensions;
using Portfolio.API.Infrastructure.Logging;

namespace Portfolio.API.Features.Telemetry;

public class CvDownloadService : ICvDownloadService
{
    private const string NotificationSenderName = "Portfolio";

    private readonly AppDbContext _context;
    private readonly IActivityLogger _activityLogger;
    private readonly IMemoryCache _cache;
    private readonly IEmailSender _emailSender;
    private readonly ResendOptions _emailOptions;
    private readonly CvDownloadOptions _options;
    private readonly ILogger<CvDownloadService> _logger;

    public CvDownloadService(
        AppDbContext context,
        IActivityLogger activityLogger,
        IMemoryCache cache,
        IEmailSender emailSender,
        IOptions<ResendOptions> emailOptions,
        IOptions<CvDownloadOptions> options,
        ILogger<CvDownloadService> logger)
    {
        _context = context;
        _activityLogger = activityLogger;
        _cache = cache;
        _emailSender = emailSender;
        _emailOptions = emailOptions.Value;
        _options = options.Value;
        _logger = logger;
    }

    public async Task RecordAsync(Guid fileId, string fileName, HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        var request = httpContext.Request;
        if (httpContext.User.IsAdmin()) return;

        var range = request.Headers.Range.ToString();
        if (!string.IsNullOrEmpty(range) && !range.StartsWith("bytes=0", StringComparison.Ordinal)) return;

        // A browser often asks twice (preview, then save), and a bot may fetch again and again: one entry per address
        // and file every ten minutes, whatever the label.
        var ip = httpContext.GetClientIpAddress();
        var key = $"cv-download:{ip}:{fileId}";
        if (_cache.TryGetValue(key, out _)) return;
        _cache.Set(key, true, TimeSpan.FromMinutes(10));

        try
        {
            var userAgent = request.Headers.UserAgent.ToString();
            var source = CvDownloadClassifier.NormalizeSource(request.Query["via"]);
            var referrer = request.Headers.Referer.ToString();
            var country = request.Headers["CF-IPCountry"].ToString();

            var download = new CvDownload
            {
                Referrer = Cut(string.IsNullOrEmpty(referrer) ? "direct" : referrer, 255),
                CountryCode = Cut(string.IsNullOrEmpty(country) ? "GLOBAL" : country, 10),
                IpAddress = Cut(ip, 50),
                Label = CvDownloadClassifier.Classify(userAgent, source),
                UserAgent = Cut(userAgent, 500),
                Source = source,
                Timestamp = DateTime.UtcNow
            };

            await _context.CvDownloads.AddAsync(download, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            var isBot = download.Label == CvDownloadLabels.Bot;
            await _activityLogger.LogAsync(
                isBot ? "CV_DOWNLOAD_BOT" : "CV_DOWNLOAD",
                "Media",
                fileId.ToString(),
                Summary(download, fileName),
                JsonSerializer.Serialize(new { label = download.Label, source = download.Source, country = download.CountryCode }),
                actor: isBot ? "bot" : "visitor");

            if (download.Label == CvDownloadLabels.LikelyHuman)
            {
                await QueueOwnerAlertAsync(download, fileName, httpContext, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            // Counting a download must never stop the visitor from getting the file.
            _logger.LogWarning(ex, "Could not record a CV download.");
        }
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

    /// <summary>
    /// Decides now whether today's limit allows an email, and sends it once the file has gone out, so the download is
    /// not held up by the email provider. A failed email is only logged.
    /// </summary>
    private async Task QueueOwnerAlertAsync(CvDownload download, string fileName, HttpContext httpContext, CancellationToken cancellationToken)
    {
        if (_options.AlertDailyLimit <= 0) return;
        if (string.IsNullOrWhiteSpace(_emailOptions.OwnerEmail) || string.IsNullOrWhiteSpace(_emailOptions.NotifyFromAddress))
        {
            _logger.LogWarning("CV download alert skipped: Resend OwnerEmail or NotifyFromAddress is not set.");
            return;
        }

        // Counted from the table (this download included), so the limit holds across restarts and several servers.
        var since = DateTime.UtcNow.Date;
        var sentToday = await _context.CvDownloads.AsNoTracking()
            .CountAsync(d => d.Label == CvDownloadLabels.LikelyHuman && d.Timestamp >= since, cancellationToken);
        if (sentToday > _options.AlertDailyLimit) return;

        var content = CvDownloadEmailTemplates.OwnerAlert(download, fileName, sentToday, _options.AlertDailyLimit);
        var message = new EmailMessage(
            From: $"{NotificationSenderName} <{_emailOptions.NotifyFromAddress}>",
            To: _emailOptions.OwnerEmail,
            Subject: _emailOptions.SubjectPrefix + content.Subject,
            Html: content.Html,
            Text: content.Text,
            IdempotencyKey: $"cv-download-{download.Id}");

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
            }
        });
    }

    /// <summary>Keeps a value inside its column: a too long one would make the whole row fail to save.</summary>
    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
