using System.ComponentModel.DataAnnotations;

namespace Portfolio.API.Core.Entities;

/// <summary>How sure the API is that a person, not a program, downloaded the CV.</summary>
public static class CvDownloadLabels
{
    /// <summary>The client said it is a bot, crawler, link preview or script, or sent no User-Agent at all.</summary>
    public const string Bot = "bot";

    /// <summary>An ordinary browser that came from a click on one of the site's CV buttons.</summary>
    public const string LikelyHuman = "likely-human";

    /// <summary>An ordinary browser opening the file directly (a shared or bookmarked link), or a script posing as one.</summary>
    public const string Unsure = "unsure";
}

public class CvDownload
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [MaxLength(255)]
    public string Referrer { get; set; } = string.Empty;

    [MaxLength(10)]
    public string CountryCode { get; set; } = string.Empty;

    [MaxLength(50)]
    public string IpAddress { get; set; } = string.Empty;

    /// <summary>One of <see cref="CvDownloadLabels"/>. Downloads recorded before labels existed are "unsure".</summary>
    [MaxLength(20)]
    public string Label { get; set; } = CvDownloadLabels.Unsure;

    [MaxLength(500)]
    public string UserAgent { get; set; } = string.Empty;

    /// <summary>Which CV button was clicked ("home", "command-palette"); empty when the file was opened directly.</summary>
    [MaxLength(30)]
    public string Source { get; set; } = string.Empty;

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
