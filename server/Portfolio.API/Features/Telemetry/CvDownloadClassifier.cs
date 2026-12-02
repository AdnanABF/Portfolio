using Portfolio.API.Core.Entities;
using Portfolio.API.Infrastructure.Visitors;

namespace Portfolio.API.Features.Telemetry;

/// <summary>
/// Decides whether a CV download looks like a person or a program. It only has what the request says about itself,
/// so it is an estimate: a script that copies a browser's User-Agent and the button marker passes as a person.
/// </summary>
public static class CvDownloadClassifier
{
    /// <summary>The CV buttons on the site add <c>?via=&lt;one of these&gt;</c> to the link when clicked.</summary>
    public static readonly IReadOnlySet<string> KnownSources = new HashSet<string>(StringComparer.Ordinal)
    {
        "home",
        "command-palette"
    };

    /// <summary>The button the download came from, or empty when the marker is missing or not one the site uses.</summary>
    public static string NormalizeSource(string? via)
    {
        var value = via?.Trim().ToLowerInvariant() ?? string.Empty;
        return KnownSources.Contains(value) ? value : string.Empty;
    }

    public static string Classify(string? userAgent, string source)
    {
        if (ClientClassifier.IsAutomated(userAgent)) return CvDownloadLabels.Bot;
        return string.IsNullOrEmpty(source) ? CvDownloadLabels.Unsure : CvDownloadLabels.LikelyHuman;
    }
}
