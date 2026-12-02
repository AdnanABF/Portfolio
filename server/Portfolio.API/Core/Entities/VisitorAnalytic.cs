using System.ComponentModel.DataAnnotations;

namespace Portfolio.API.Core.Entities;

/// <summary>Whether a page view came from a person's browser or a program that runs pages (a crawler, a test tool).</summary>
public static class VisitLabels
{
    public const string Bot = "bot";
    public const string Human = "likely-human";
}

/// <summary>One page view on the public website, reported by the page itself once it has loaded.</summary>
public class VisitorAnalytic
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [MaxLength(255)]
    public string Path { get; set; } = string.Empty;

    [MaxLength(255)]
    public string Referrer { get; set; } = string.Empty;

    /// <summary>Two-letter country code from the IP address; empty when unknown.</summary>
    [MaxLength(10)]
    public string CountryCode { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Region { get; set; } = string.Empty;

    [MaxLength(100)]
    public string City { get; set; } = string.Empty;

    [MaxLength(50)]
    public string IpAddress { get; set; } = string.Empty;

    [MaxLength(500)]
    public string UserAgent { get; set; } = string.Empty;

    /// <summary>One of <see cref="VisitLabels"/>.</summary>
    [MaxLength(20)]
    public string Label { get; set; } = VisitLabels.Human;

    /// <summary>Desktop, Mobile, Tablet, Bot or Unknown.</summary>
    [MaxLength(50)]
    public string DeviceType { get; set; } = string.Empty;

    [MaxLength(100)]
    public string DeviceModel { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Browser { get; set; } = string.Empty;

    [MaxLength(20)]
    public string BrowserVersion { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Os { get; set; } = string.Empty;

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
