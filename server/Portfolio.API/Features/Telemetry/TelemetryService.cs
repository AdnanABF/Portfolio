using Microsoft.EntityFrameworkCore;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;

namespace Portfolio.API.Features.Telemetry;

public class TelemetryService : ITelemetryService
{
    private readonly AppDbContext _context;

    public TelemetryService(AppDbContext context)
    {
        _context = context;
    }

    public async Task TrackVisitAsync(VisitorPingDto dto, HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        var country = httpContext.Request.Headers["CF-IPCountry"].ToString();
        var city = httpContext.Request.Headers["CF-IPCity"].ToString();
        var ua = httpContext.Request.Headers["User-Agent"].ToString();

        var analytic = new VisitorAnalytic
        {
            Path = dto.Path.Length > 255 ? dto.Path[..255] : dto.Path,
            Referrer = (dto.Referrer ?? "").Length > 255 ? (dto.Referrer ?? "")[..255] : (dto.Referrer ?? ""),
            CountryCode = string.IsNullOrEmpty(country) ? "GLOBAL" : country,
            City = city,
            DeviceType = ua.Contains("Mobile", StringComparison.OrdinalIgnoreCase) ? "Mobile" : "Desktop",
            Browser = ua.Contains("Chrome", StringComparison.OrdinalIgnoreCase) ? "Chrome" : "Other",
            Timestamp = DateTime.UtcNow
        };

        await _context.VisitorAnalytics.AddAsync(analytic, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<AnalyticsSummaryDto> GetAnalyticsSummaryAsync(CancellationToken cancellationToken = default)
    {
        var totalViews = await _context.VisitorAnalytics.CountAsync(cancellationToken);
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

        var topProjects = await _context.VisitorAnalytics
            .Where(v => v.Path.StartsWith("/projects/"))
            .GroupBy(v => v.Path.Replace("/projects/", ""))
            .Select(g => new TopProjectDto { Slug = g.Key, Views = g.Count() })
            .OrderByDescending(x => x.Views)
            .Take(5)
            .ToListAsync(cancellationToken);

        var topReferrers = await _context.VisitorAnalytics
            .Where(v => !string.IsNullOrEmpty(v.Referrer))
            .GroupBy(v => v.Referrer)
            .Select(g => new ReferrerCountDto { Referrer = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(5)
            .ToListAsync(cancellationToken);

        var topCountries = await _context.VisitorAnalytics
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
