namespace Portfolio.API.Features.Telemetry;

public interface ICvDownloadService
{
    /// <summary>
    /// Records one visitor's CV download with its label, logs it and, for a likely person, emails the owner once the
    /// file has been sent. Does nothing for the owner's own preview, for the later parts of a ranged request and for
    /// repeats from the same address within ten minutes. Never throws: counting must not stop the download.
    /// </summary>
    Task RecordAsync(Guid fileId, string fileName, HttpContext httpContext, CancellationToken cancellationToken = default);
}
