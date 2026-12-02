namespace Portfolio.API.Features.Telemetry;

/// <summary>A page view, sent by the website once a public page has loaded.</summary>
public class VisitorPingDto
{
    /// <summary>The page's path, for example "/projects/my-app" (no address, query or hash).</summary>
    public string Path { get; set; } = string.Empty;
    /// <summary>Where the visitor came from; only the first page of a visit has one.</summary>
    public string? Referrer { get; set; }
}

public class AnalyticsSummaryDto
{
    /// <summary>Page views by people; bots are left out.</summary>
    public int TotalPageViews { get; set; }
    /// <summary>CV downloads by people and unsure ones; bots are left out.</summary>
    public int TotalCvDownloads { get; set; }
    public int CvDownloadsLikelyHuman { get; set; }
    public int CvDownloadsUnsure { get; set; }
    public int CvDownloadsBot { get; set; }
    public int TotalInquiries { get; set; }
    public int UnreadInquiries { get; set; }
    public int ActiveSessionsCount { get; set; }
    /// <summary>Everyone who is not soft-deleted.</summary>
    public int TotalUsers { get; set; }
    /// <summary>Users who signed in during the last 30 days (not deleted).</summary>
    public int UsersLoggedInLast30Days { get; set; }
    public List<TopProjectDto> TopProjects { get; set; } = new();
    public List<ReferrerCountDto> TopReferrers { get; set; } = new();
    public List<CountryCountDto> TopCountries { get; set; } = new();
}

public class TopProjectDto
{
    public string Slug { get; set; } = string.Empty;
    public int Views { get; set; }
}

public class ReferrerCountDto
{
    public string Referrer { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class CountryCountDto
{
    public string CountryCode { get; set; } = string.Empty;
    public int Count { get; set; }
}

/// <summary>Search, filter and paging options for the admin visits list (bound from the query string).</summary>
public class VisitQuery
{
    /// <summary>Matches the page, referrer, place, browser, system, device or IP (case-insensitive, partial).</summary>
    public string? Search { get; set; }
    /// <summary>"likely-human" or "bot". Empty means both. Only narrows the list; the summary always shows both.</summary>
    public string? Label { get; set; }
    /// <summary>Inclusive lower bound on the visit time.</summary>
    public DateTimeOffset? From { get; set; }
    /// <summary>Exclusive upper bound on the visit time.</summary>
    public DateTimeOffset? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

public class VisitDto
{
    public Guid Id { get; set; }
    public string Path { get; set; } = string.Empty;
    public string Referrer { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string CountryName { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string DeviceType { get; set; } = string.Empty;
    public string DeviceModel { get; set; } = string.Empty;
    public string Browser { get; set; } = string.Empty;
    public string BrowserVersion { get; set; } = string.Empty;
    public string Os { get; set; } = string.Empty;
    public string UserAgent { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
}

/// <summary>A name and how many visits it has, for the summary's top lists.</summary>
public class NameCountDto
{
    public string Name { get; set; } = string.Empty;
    public int Count { get; set; }
}

/// <summary>
/// Totals for the date range and search (not the people/bots filter). The top lists count people only, so a crawler
/// walking every page does not push real pages out.
/// </summary>
public class VisitSummaryDto
{
    public int Views { get; set; }
    public int HumanViews { get; set; }
    public int BotViews { get; set; }
    /// <summary>People counted once per address and browser.</summary>
    public int UniqueVisitors { get; set; }
    public List<NameCountDto> TopPages { get; set; } = new();
    public List<NameCountDto> TopCountries { get; set; } = new();
    public List<NameCountDto> TopReferrers { get; set; } = new();
    public List<NameCountDto> Devices { get; set; } = new();
    public List<NameCountDto> Browsers { get; set; } = new();
}

public class VisitPage
{
    public List<VisitDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public VisitSummaryDto Summary { get; set; } = new();
}
