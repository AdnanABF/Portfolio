namespace Portfolio.API.Features.Telemetry;

/// <summary>Settings for CV download logging, limits and alerts, bound from the "CvDownloads" configuration section.</summary>
public class CvDownloadOptions
{
    public const string SectionName = "CvDownloads";

    /// <summary>
    /// The most "CV downloaded" emails sent to the owner in one day (UTC), so a busy day or a clever bot cannot fill
    /// the inbox. Only likely-human downloads send one. 0 turns the emails off.
    /// </summary>
    public int AlertDailyLimit { get; set; } = 10;

    /// <summary>After an alert, the same person (address and browser) sends no other one for this many minutes.</summary>
    public int AlertRepeatMinutes { get; set; } = 10;

    /// <summary>
    /// Requests from the same person for the same file within this many seconds are one download: some browsers fetch
    /// the file twice for one click (iPhone Safari asks for a tiny piece first). 0 logs every request.
    /// </summary>
    public int DuplicateWindowSeconds { get; set; } = 5;

    /// <summary>
    /// The most CV downloads one person (address and browser) may make in <see cref="PersonWindowMinutes"/>. Two
    /// people on the same network have different browsers, so one does not use up the other's. 0 means no limit.
    /// </summary>
    public int PersonLimit { get; set; } = 20;

    public int PersonWindowMinutes { get; set; } = 10;

    /// <summary>
    /// The most CV downloads from one address in an hour, whatever the browser says. It stops a script that changes
    /// its User-Agent each time, and is high enough for an office or a mobile network. 0 means no limit.
    /// </summary>
    public int NetworkLimitPerHour { get; set; } = 200;
}
