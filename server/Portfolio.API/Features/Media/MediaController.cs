using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Portfolio.API.Features.Telemetry;

namespace Portfolio.API.Features.Media;

[ApiController]
[Route("api/[controller]")]
public class MediaController : ControllerBase
{
    private readonly IMediaService _mediaService;
    private readonly IValidator<MediaUploadRequest> _uploadValidator;
    private readonly ICvDownloadService _cvDownloads;

    public MediaController(
        IMediaService mediaService,
        IValidator<MediaUploadRequest> uploadValidator,
        ICvDownloadService cvDownloads)
    {
        _mediaService = mediaService;
        _uploadValidator = uploadValidator;
        _cvDownloads = cvDownloads;
    }

    /// <summary>
    /// Counts a visitor's CV download and keeps the CV out of search results. The CV is public on purpose, but a search
    /// engine listing it would put the owner's details in front of anyone searching their name.
    /// Browsers must ask again each time they open it (they may keep it, but must check it is current), so every
    /// download reaches the API and is counted.
    /// </summary>
    /// <returns>False when the visitor is over the download limit.</returns>
    private async Task<bool> HandleCvAsync(MediaFileResult file, CancellationToken cancellationToken)
    {
        if (file.Category != MediaService.CvCategory) return true;
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.CacheControl = "no-cache";
        return await _cvDownloads.RecordAsync(file.Id, file.FileName, HttpContext, cancellationToken);
    }

    private ObjectResult TooManyCvDownloads()
    {
        Response.Headers.RetryAfter = "600";
        return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Too many downloads. Try again in a few minutes." });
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

        if (!await HandleCvAsync(fileResult, cancellationToken)) return TooManyCvDownloads();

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

        if (!await HandleCvAsync(fileResult, cancellationToken)) return TooManyCvDownloads();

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
