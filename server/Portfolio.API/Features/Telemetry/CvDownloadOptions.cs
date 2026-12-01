namespace Portfolio.API.Features.Telemetry;

/// <summary>Settings for CV download alerts, bound from the "CvDownloads" configuration section.</summary>
public class CvDownloadOptions
{
    public const string SectionName = "CvDownloads";

    /// <summary>
    /// The most "CV downloaded" emails sent to the owner in one day (UTC), so a busy day or a clever bot cannot fill
    /// the inbox. Only likely-human downloads send one. 0 turns the emails off.
    /// </summary>
    public int AlertDailyLimit { get; set; } = 10;
}
