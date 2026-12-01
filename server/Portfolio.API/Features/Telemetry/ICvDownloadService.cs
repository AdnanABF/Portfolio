namespace Portfolio.API.Features.Telemetry;

public interface ICvDownloadService
{
    /// <summary>
    /// Records one visitor's CV download with its label, location and device, logs it and, for a likely person, emails
    /// the owner once the file has been sent. Not recorded: the owner's own preview, the later parts of a ranged
    /// request, and a repeat of the same request within a few seconds. Never throws: counting must not stop the
    /// download.
    /// </summary>
    /// <returns>False when this visitor has hit the download limit and must get 429 instead of the file.</returns>
    Task<bool> RecordAsync(Guid fileId, string fileName, HttpContext httpContext, CancellationToken cancellationToken = default);
}
