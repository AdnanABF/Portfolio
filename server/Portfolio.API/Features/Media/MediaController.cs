using System.Security.Claims;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Net.Http.Headers;
using Portfolio.API.Features.Telemetry;
using Portfolio.API.Infrastructure.Extensions;
using Portfolio.API.Infrastructure.Logging;

namespace Portfolio.API.Features.Media;

[ApiController]
[Route("api/[controller]")]
public class MediaController : ControllerBase
{
    private readonly IMediaService _mediaService;
    private readonly IValidator<MediaUploadRequest> _uploadValidator;
    private readonly ITelemetryService _telemetry;
    private readonly IActivityLogger _activityLogger;
    private readonly IMemoryCache _cache;

    /// <summary>Crawlers, link previewers and headless browsers: they fetch the file but nobody downloaded it.</summary>
    private static readonly Regex AutomatedClient = new(
        "bot|crawl|spider|slurp|preview|facebookexternalhit|embedly|headless", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public MediaController(
        IMediaService mediaService,
        IValidator<MediaUploadRequest> uploadValidator,
        ITelemetryService telemetry,
        IActivityLogger activityLogger,
        IMemoryCache cache)
    {
        _mediaService = mediaService;
        _uploadValidator = uploadValidator;
        _telemetry = telemetry;
        _activityLogger = activityLogger;
        _cache = cache;
    }

    /// <summary>
    /// Counts and logs a visitor's CV download (IP, device and country come from the request). Skipped for the owner
    /// previewing their own CV, for crawlers and link previewers, for the later parts of a ranged request, and for repeats
    /// from the same address within ten minutes (a browser often asks twice: preview, then save). Never fails the download.
    /// </summary>
    private async Task RecordCvDownloadAsync(MediaFileResult file, CancellationToken cancellationToken)
    {
        if (file.Category != MediaService.CvCategory || User.IsAdmin()) return;
        if (AutomatedClient.IsMatch(Request.Headers.UserAgent.ToString())) return;

        var range = Request.Headers.Range.ToString();
        if (!string.IsNullOrEmpty(range) && !range.StartsWith("bytes=0", StringComparison.Ordinal)) return;

        var key = $"cv-download:{HttpContext.GetClientIpAddress()}:{file.Id}";
        if (_cache.TryGetValue(key, out _)) return;
        _cache.Set(key, true, TimeSpan.FromMinutes(10));

        try
        {
            var referrer = Request.Headers.Referer.ToString();
            await _telemetry.TrackCvDownloadAsync(new CvDownloadPingDto { Referrer = string.IsNullOrEmpty(referrer) ? "direct" : referrer }, HttpContext, cancellationToken);
            await _activityLogger.LogAsync("CV_DOWNLOAD", "Media", file.Id.ToString(), $"CV downloaded ({file.FileName}).", actor: "visitor");
        }
        catch (Exception)
        {
            // Counting a download must never stop the visitor from getting the file.
        }
    }

    /// <summary>
    /// Headers that stop an uploaded file being treated as anything but what it is: browsers must not guess the type,
    /// and an SVG (only older uploads can be one) is shown with scripts switched off.
    /// </summary>
    private void AddSafetyHeaders(MediaFileResult file)
    {
        Response.Headers.XContentTypeOptions = "nosniff";
        if (file.ContentType == "image/svg+xml")
        {
            Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
        }
    }

    /// <summary>
    /// A file's content never changes, but whether visitors may see it can: a project image stops being public when the
    /// project goes back to draft. Such files are kept by caches for five minutes only; always-public files for a year.
    /// </summary>
    private static string CacheControlFor(MediaFileResult file) => file switch
    {
        { IsPublic: false } => "private, no-cache, no-store",
        { AccessCanChange: true } => "public, max-age=300",
        _ => "public, max-age=31536000, immutable"
    };

    [Authorize(Roles = "Admin,SuperAdmin")]
    [HttpPost("upload")]
    [RequestSizeLimit(20 * 1024 * 1024)] // 20 MB max
    public async Task<ActionResult<MediaUploadResponse>> Upload(
        [FromForm] MediaUploadRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await _uploadValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return BadRequest(validation.ToDictionary());
        }

        Guid? userId = null;
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdStr, out var parsedUserId))
        {
            userId = parsedUserId;
        }

        var result = await _mediaService.UploadAsync(
            request.File,
            MediaCategories.Normalize(request.Category)!,
            request.EntityId,
            request.EntityType,
            request.AccessPolicy ?? "Inherit",
            userId,
            cancellationToken);

        return Ok(result);
    }

    [AllowAnonymous]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetMedia(Guid id, CancellationToken cancellationToken)
    {
        var fileResult = await _mediaService.GetFileAsync(id, User, cancellationToken);
        if (fileResult == null)
        {
            return NotFound(new { message = "Media asset not found or access denied." });
        }

        Response.Headers.CacheControl = CacheControlFor(fileResult);
        AddSafetyHeaders(fileResult);

        await RecordCvDownloadAsync(fileResult, cancellationToken);

        // A CV opens in the browser, but is saved under its proper name ("Adnan CV <date>").
        if (fileResult.Category == MediaService.CvCategory)
        {
            Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileName = fileResult.FileName }.ToString();
        }

        return PhysicalFile(fileResult.PhysicalPath, fileResult.ContentType, enableRangeProcessing: true);
    }

    [AllowAnonymous]
    [HttpGet("{id:guid}/download")]
    public async Task<IActionResult> DownloadMedia(Guid id, CancellationToken cancellationToken)
    {
        var fileResult = await _mediaService.GetFileAsync(id, User, cancellationToken);
        if (fileResult == null)
        {
            return NotFound(new { message = "Media asset not found or access denied." });
        }

        Response.Headers.CacheControl = CacheControlFor(fileResult);
        AddSafetyHeaders(fileResult);

        await RecordCvDownloadAsync(fileResult, cancellationToken);

        return PhysicalFile(fileResult.PhysicalPath, fileResult.ContentType, fileDownloadName: fileResult.FileName, enableRangeProcessing: true);
    }

    [Authorize(Roles = "Admin,SuperAdmin")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteMedia(Guid id, CancellationToken cancellationToken)
    {
        var success = await _mediaService.DeleteAsync(id, cancellationToken);
        if (!success)
        {
            return NotFound(new { message = "Media asset not found." });
        }

        return NoContent();
    }
}
