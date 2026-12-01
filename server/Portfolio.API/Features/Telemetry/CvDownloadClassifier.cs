using System.Text.RegularExpressions;
using Portfolio.API.Core.Entities;

namespace Portfolio.API.Features.Telemetry;

/// <summary>
/// Decides whether a CV download looks like a person or a program. It only has what the request says about itself,
/// so it is an estimate: a script that copies a browser's User-Agent and the button marker passes as a person.
/// </summary>
public static partial class CvDownloadClassifier
{
    /// <summary>The CV buttons on the site add <c>?via=&lt;one of these&gt;</c> to the link when clicked.</summary>
    public static readonly IReadOnlySet<string> KnownSources = new HashSet<string>(StringComparer.Ordinal)
    {
        "home",
        "command-palette"
    };

    // Crawlers and link previews (they fetch a link when it is shared in a chat), plus the common HTTP tools and
    // libraries scripts use. Real browsers never say any of these words in their User-Agent.
    [GeneratedRegex(
        "bot|crawl|spider|slurp|preview|facebookexternalhit|embedly|headless|lighthouse|pingdom|uptime|monitor|" +
        "whatsapp|telegram|slack|discord|skype|curl|wget|python|httpclient|http-client|okhttp|java/|go-http|axios|" +
        "node-fetch|undici|libwww|scrapy|postman|insomnia|httpie|aiohttp|php|ruby|perl|powershell|winhttp",
        RegexOptions.IgnoreCase)]
    private static partial Regex AutomatedClient();

    /// <summary>The button the download came from, or empty when the marker is missing or not one the site uses.</summary>
    public static string NormalizeSource(string? via)
    {
        var value = via?.Trim().ToLowerInvariant() ?? string.Empty;
        return KnownSources.Contains(value) ? value : string.Empty;
    }

    public static string Classify(string? userAgent, string source)
    {
        if (string.IsNullOrWhiteSpace(userAgent) || AutomatedClient().IsMatch(userAgent)) return CvDownloadLabels.Bot;
        return string.IsNullOrEmpty(source) ? CvDownloadLabels.Unsure : CvDownloadLabels.LikelyHuman;
    }
}
