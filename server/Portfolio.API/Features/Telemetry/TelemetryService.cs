using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;
using Portfolio.API.Infrastructure.Extensions;
using Portfolio.API.Infrastructure.Querying;
using Portfolio.API.Infrastructure.Visitors;

namespace Portfolio.API.Features.Telemetry;

public class TelemetryService : ITelemetryService
{
    /// <summary>A reload of the same page by the same person within this time is one view.</summary>
    private static readonly TimeSpan RepeatViewWindow = TimeSpan.FromSeconds(30);

    private readonly AppDbContext _context;
    private readonly IClientDetailsReader _clients;
    private readonly IMemoryCache _cache;
    private readonly IConfiguration _configuration;

    public TelemetryService(AppDbContext context, IClientDetailsReader clients, IMemoryCache cache, IConfiguration configuration)
    {
        _context = context;
        _clients = clients;
        _cache = cache;
        _configuration = configuration;
    }

    public async Task TrackVisitAsync(VisitorPingDto dto, HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        // The owner looking at their own site, and the admin area, are not visits.
        if (httpContext.User.IsAdmin()) return;
        // Only the page itself: a query or fragment could carry a one-time token (the website never sends one).
        var path = dto.Path.Trim();
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0) path = path[..cut];
        if (path.Length == 0) path = "/";
        if (path.Equals("/admin", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/admin/", StringComparison.OrdinalIgnoreCase)) return;

        var client = _clients.Read(httpContext);
        var repeatKey = $"visit:{client.IpAddress}|{client.UserAgent}|{path}";
        if (_cache.TryGetValue(repeatKey, out _)) return;
        _cache.Set(repeatKey, true, RepeatViewWindow);

        var visit = new VisitorAnalytic
        {
            Path = Cut(path, 255),
            Referrer = OutsideReferrer(dto.Referrer, httpContext),
            CountryCode = Cut(client.Location.CountryCode, 10),
            Region = Cut(client.Location.Region, 100),
            City = Cut(client.Location.City, 100),
            IpAddress = Cut(client.IpAddress, 50),
            UserAgent = Cut(client.UserAgent, 500),
            Label = client.IsAutomated ? VisitLabels.Bot : VisitLabels.Human,
            DeviceType = client.DeviceType,
            DeviceModel = client.DeviceModel,
            Browser = client.Browser,
            BrowserVersion = client.BrowserVersion,
            Os = client.Os,
            Timestamp = DateTime.UtcNow
        };

        await _context.VisitorAnalytics.AddAsync(visit, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<VisitPage> GetVisitsAsync(VisitQuery query, CancellationToken cancellationToken = default)
    {
        // The summary covers the date range and search; the people/bots filter only narrows the list below it.
        var scope = _context.VisitorAnalytics.AsNoTracking().AsQueryable();
        if (query.From.HasValue)
        {
            var from = query.From.Value.UtcDateTime;
            scope = scope.Where(v => v.Timestamp >= from);
        }
        if (query.To.HasValue)
        {
            var to = query.To.Value.UtcDateTime;
            scope = scope.Where(v => v.Timestamp < to);
        }

        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var pattern = $"%{LikeEscaper.Escape(search)}%";
            var esc = LikeEscaper.EscapeCharacter;
            scope = scope.Where(v =>
                EF.Functions.ILike(v.Path, pattern, esc) ||
                EF.Functions.ILike(v.Referrer, pattern, esc) ||
                EF.Functions.ILike(v.CountryCode, pattern, esc) ||
                EF.Functions.ILike(v.Region, pattern, esc) ||
                EF.Functions.ILike(v.City, pattern, esc) ||
                EF.Functions.ILike(v.Browser, pattern, esc) ||
                EF.Functions.ILike(v.Os, pattern, esc) ||
                EF.Functions.ILike(v.DeviceType, pattern, esc) ||
                EF.Functions.ILike(v.DeviceModel, pattern, esc) ||
                EF.Functions.ILike(v.IpAddress, pattern, esc));
        }

        var list = string.IsNullOrWhiteSpace(query.Label) ? scope : scope.Where(v => v.Label == query.Label);
        var totalCount = await list.CountAsync(cancellationToken);
        var rows = await list
            .OrderByDescending(v => v.Timestamp)
            .ThenByDescending(v => v.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return new VisitPage
        {
            Items = rows.Select(ToDto).ToList(),
            TotalCount = totalCount,
            Page = query.Page,
            PageSize = query.PageSize,
            Summary = await SummarizeAsync(scope, cancellationToken)
        };
    }

    private static async Task<VisitSummaryDto> SummarizeAsync(IQueryable<VisitorAnalytic> scope, CancellationToken cancellationToken)
    {
        var byLabel = await scope
            .GroupBy(v => v.Label)
            .Select(g => new { Label = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var people = scope.Where(v => v.Label != VisitLabels.Bot);

        var uniqueVisitors = await people.Select(v => new { v.IpAddress, v.UserAgent }).Distinct().CountAsync(cancellationToken);

        async Task<List<NameCountDto>> Top(IQueryable<string> values, int take) =>
            await values
                .GroupBy(v => v)
                .Select(g => new NameCountDto { Name = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count).ThenBy(x => x.Name)
                .Take(take)
                .ToListAsync(cancellationToken);

        var countries = await Top(people.Select(v => v.CountryCode), 8);
        foreach (var country in countries) country.Name = CountryName(country.Name);

        return new VisitSummaryDto
        {
            Views = byLabel.Sum(x => x.Count),
            HumanViews = byLabel.Where(x => x.Label != VisitLabels.Bot).Sum(x => x.Count),
            BotViews = byLabel.Where(x => x.Label == VisitLabels.Bot).Sum(x => x.Count),
            UniqueVisitors = uniqueVisitors,
            TopPages = await Top(people.Select(v => v.Path), 8),
            TopCountries = countries,
            TopReferrers = await Top(people.Where(v => v.Referrer != "").Select(v => v.Referrer), 8),
            Devices = await Top(people.Select(v => v.DeviceType == "" ? DeviceTypes.Unknown : v.DeviceType), 6),
            Browsers = await Top(people.Select(v => v.Browser == "" ? "Unknown" : v.Browser), 6)
        };
    }

    /// <summary>"Unknown" for rows without a country (older ones say "GLOBAL").</summary>
    private static string CountryName(string code)
    {
        if (string.IsNullOrEmpty(code) || code == "GLOBAL") return "Unknown";
        var name = CountryNames.For(code);
        return string.IsNullOrEmpty(name) ? code : name;
    }

    private static VisitDto ToDto(VisitorAnalytic v)
    {
        var code = v.CountryCode == "GLOBAL" ? "" : v.CountryCode;
        return new VisitDto
        {
            Id = v.Id,
            Path = v.Path,
            Referrer = v.Referrer,
            Label = v.Label,
            CountryCode = code,
            CountryName = CountryNames.For(code),
            Region = v.Region,
            City = v.City,
            IpAddress = v.IpAddress,
            DeviceType = v.DeviceType,
            DeviceModel = v.DeviceModel,
            Browser = v.Browser,
            BrowserVersion = v.BrowserVersion,
            Os = v.Os,
            UserAgent = v.UserAgent,
            Timestamp = v.Timestamp
        };
    }

    /// <summary>
    /// Where the visitor came from: only another site, without its query. A referrer on this site is a move between
    /// its own pages, and its address could carry a one-time token (a password reset link). The site is known from
    /// the request's Origin (sent by the browser with every same-site POST) and App:PublicBaseUrl.
    /// </summary>
    private string OutsideReferrer(string? referrer, HttpContext httpContext)
    {
        var cleaned = Referrers.Clean(referrer);
        if (cleaned.Length == 0) return "";
        var site = new[] { httpContext.Request.Headers.Origin.ToString(), _configuration["App:PublicBaseUrl"] };
        return Referrers.IsOnSite(cleaned, site) ? "" : cleaned;
    }

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];

    public async Task<AnalyticsSummaryDto> GetAnalyticsSummaryAsync(CancellationToken cancellationToken = default)
    {
        // Bots are kept on the visits page but are not visits by people.
        var people = _context.VisitorAnalytics.Where(v => v.Label != VisitLabels.Bot);
        var totalViews = await people.CountAsync(cancellationToken);
        // Bots are kept for the activity log but are not downloads; the total counts people and unsure ones.
        var cvByLabel = await _context.CvDownloads
            .GroupBy(d => d.Label)
            .Select(g => new { Label = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Label, x => x.Count, cancellationToken);
        int CvCount(string label) => cvByLabel.TryGetValue(label, out var count) ? count : 0;
        var totalInquiries = await _context.ContactInquiries.CountAsync(cancellationToken);
        var unreadInquiries = await _context.ContactInquiries.CountAsync(i => i.Status == ContactInquiryStatuses.Unread, cancellationToken);
        var activeSessions = await _context.UserSessions.CountAsync(
            s => !s.IsRevoked && (DateTime.UtcNow - s.LastActiveAt).TotalMinutes < 5, 
            cancellationToken);

        var since = DateTime.UtcNow.AddDays(-30);
        var totalUsers = await _context.Users.CountAsync(u => u.DeletedAt == null, cancellationToken);
        var usersLoggedIn = await _context.Users.CountAsync(u => u.DeletedAt == null && u.LastLoginAt >= since, cancellationToken);

        var topProjects = await people
            .Where(v => v.Path.StartsWith("/projects/"))
            .GroupBy(v => v.Path.Replace("/projects/", ""))
            .Select(g => new TopProjectDto { Slug = g.Key, Views = g.Count() })
            .OrderByDescending(x => x.Views)
            .Take(5)
            .ToListAsync(cancellationToken);

        var topReferrers = await people
            .Where(v => !string.IsNullOrEmpty(v.Referrer))
            .GroupBy(v => v.Referrer)
            .Select(g => new ReferrerCountDto { Referrer = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(5)
            .ToListAsync(cancellationToken);

        var topCountries = await people
            .GroupBy(v => v.CountryCode)
            .Select(g => new CountryCountDto { CountryCode = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(5)
            .ToListAsync(cancellationToken);

        return new AnalyticsSummaryDto
        {
            TotalPageViews = totalViews,
            TotalCvDownloads = CvCount(CvDownloadLabels.LikelyHuman) + CvCount(CvDownloadLabels.Unsure),
            CvDownloadsLikelyHuman = CvCount(CvDownloadLabels.LikelyHuman),
            CvDownloadsUnsure = CvCount(CvDownloadLabels.Unsure),
            CvDownloadsBot = CvCount(CvDownloadLabels.Bot),
            TotalInquiries = totalInquiries,
            UnreadInquiries = unreadInquiries,
            ActiveSessionsCount = activeSessions,
            TotalUsers = totalUsers,
            UsersLoggedInLast30Days = usersLoggedIn,
            TopProjects = topProjects,
            TopReferrers = topReferrers,
            TopCountries = topCountries
        };
    }
}
