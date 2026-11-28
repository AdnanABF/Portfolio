using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;
using Portfolio.API.Infrastructure.Logging;

namespace Portfolio.API.Features.Media;

public class MediaService : IMediaService
{
    /// <summary>The upload category of the CV file shown on the website.</summary>
    public const string CvCategory = "cv";

    /// <summary>The upload category of project images.</summary>
    public const string ProjectsCategory = "projects";

    /// <summary>The name a CV is saved and downloaded under: the same for every version, plus the day it was uploaded.</summary>
    /// <remarks>Always the Gregorian date, whatever calendar the machine's culture uses.</remarks>
    public static string CvFileName(DateTimeOffset uploadedAt, string extension) =>
        $"Adnan CV {uploadedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}{extension}";

    private readonly AppDbContext _dbContext;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<MediaService> _logger;
    private readonly IActivityLogger _activityLogger;
    private readonly string _uploadsRoot;

    public MediaService(
        AppDbContext dbContext,
        IWebHostEnvironment env,
        IConfiguration config,
        ILogger<MediaService> logger,
        IActivityLogger activityLogger)
    {
        _dbContext = dbContext;
        _env = env;
        _config = config;
        _logger = logger;
        _activityLogger = activityLogger;
        
        _uploadsRoot = _config["Storage:LocalPath"] ?? Path.Combine(_env.ContentRootPath, "uploads");
        if (!Directory.Exists(_uploadsRoot))
        {
            Directory.CreateDirectory(_uploadsRoot);
        }
    }

    /// <summary>
    /// Where a stored file is on disk. Paths are saved as "uploads/&lt;category&gt;/&lt;file&gt;", and files are written under the
    /// uploads folder (Storage:LocalPath), so they are read from that same folder. Combining with the content root
    /// instead would only work while Storage:LocalPath happens to be the "uploads" folder next to the app.
    /// </summary>
    private string PhysicalPathOf(string storageRelativePath)
    {
        var relative = storageRelativePath.Replace('\\', '/');
        if (relative.StartsWith("uploads/", StringComparison.Ordinal)) relative = relative["uploads/".Length..];
        return Path.Combine(_uploadsRoot, relative);
    }

    public async Task<MediaUploadResponse> UploadAsync(
        IFormFile file,
        string category,
        Guid? entityId,
        string? entityType,
        string accessPolicy,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        // The controller only lets known folders through (MediaCategories); the clean-up is a second line of defence,
        // because the category becomes part of a path on disk.
        var safeCategory = string.IsNullOrWhiteSpace(category) ? "general" : Regex.Replace(category, @"[^a-zA-Z0-9_\-]", "").ToLowerInvariant();
        // Each kind of file has its own folder. It is created on its first upload, so a new server (or an empty
        // volume) needs no setup.
        var targetDir = Path.Combine(_uploadsRoot, safeCategory);
        if (!Directory.Exists(targetDir))
        {
            Directory.CreateDirectory(targetDir);
        }

        var assetId = Guid.NewGuid();
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        // A CV is always saved as "Adnan CV <date>", whatever the file was called on the owner's computer.
        // The date is the owner's day (Media:CvUtcOffsetHours, Kuwait +3 by default), not UTC's, so an upload in the
        // early hours there does not get the previous day's date.
        var displayName = safeCategory == CvCategory ? CvFileName(OwnerNow(), ext) : file.FileName;
        var rawName = Path.GetFileNameWithoutExtension(displayName);
        var safeName = Regex.Replace(rawName, @"[^a-zA-Z0-9_\-]", "-").ToLowerInvariant();
        var storedFileName = $"{assetId}_{safeName}{ext}";
        var relativeStoragePath = Path.Combine("uploads", safeCategory, storedFileName).Replace("\\", "/");
        var physicalFullPath = Path.Combine(targetDir, storedFileName);

        await using (var stream = new FileStream(physicalFullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream, cancellationToken);
        }

        var normalizedPolicy = accessPolicy switch
        {
            "Public" => "Public",
            "AdminOnly" => "AdminOnly",
            _ => "Inherit"
        };

        var mediaAsset = new MediaAsset
        {
            Id = assetId,
            FileName = displayName,
            ContentType = MediaCategories.ContentTypeFor(file.FileName),
            FileSizeBytes = file.Length,
            StorageRelativePath = relativeStoragePath,
            Category = safeCategory,
            AccessPolicy = normalizedPolicy,
            EntityId = entityId,
            EntityType = entityType,
            UploadedByUserId = userId,
            CreatedAt = DateTime.UtcNow
        };

        _dbContext.MediaAssets.Add(mediaAsset);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Uploaded media asset {AssetId} ({FileName}) to category {Category} with policy {Policy}",
            assetId, displayName, safeCategory, normalizedPolicy);
        await _activityLogger.LogAsync("MEDIA_UPLOAD", "Media", assetId.ToString(),
            $"Uploaded {displayName} ({safeCategory}, {Math.Max(1, file.Length / 1024)} KB).");

        return new MediaUploadResponse
        {
            Id = assetId,
            FileName = displayName,
            ContentType = mediaAsset.ContentType,
            FileSizeBytes = mediaAsset.FileSizeBytes,
            Url = $"/api/media/{assetId}",
            Category = safeCategory,
            AccessPolicy = normalizedPolicy,
            CreatedAt = mediaAsset.CreatedAt
        };
    }

    /// <summary>
    /// The owner's current time: UTC plus Media:CvUtcOffsetHours (Kuwait, +3, by default). A missing or invalid setting
    /// means +3 too, so a typo in configuration can never make an upload fail.
    /// </summary>
    private DateTimeOffset OwnerNow()
    {
        var configured = _config["Media:CvUtcOffsetHours"];
        var hours = double.TryParse(configured, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && parsed is >= -14 and <= 14
            ? parsed
            : 3.0;
        return DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(hours));
    }

    public async Task<MediaFileResult?> GetFileAsync(
        Guid id,
        ClaimsPrincipal? user,
        CancellationToken cancellationToken = default)
    {
        var asset = await _dbContext.MediaAssets.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (asset == null)
        {
            return null;
        }

        var physicalPath = PhysicalPathOf(asset.StorageRelativePath);
        if (!File.Exists(physicalPath))
        {
            _logger.LogWarning("MediaAsset record {AssetId} exists in DB but file was not found at {Path}", id, physicalPath);
            return null;
        }

        var isAdmin = user?.Identity?.IsAuthenticated == true &&
                      (user.IsInRole("Admin") || user.IsInRole("SuperAdmin"));

        bool isAllowed;
        bool isPublic;
        var accessCanChange = false;

        switch (asset.AccessPolicy)
        {
            case "Public":
                isAllowed = true;
                isPublic = true;
                break;

            case "AdminOnly":
                isAllowed = isAdmin;
                isPublic = false;
                break;

            case "Inherit":
            default:
                // Public only while the thing it belongs to is published, so a draft's files stay private.
                // That can change, so browsers and proxies may keep such a file only briefly.
                accessCanChange = true;
                if (asset.EntityType == "Project" && asset.EntityId.HasValue)
                {
                    var project = await _dbContext.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == asset.EntityId.Value, cancellationToken);
                    isPublic = project != null && project.IsPublished;
                    isAllowed = isPublic || isAdmin;
                }
                else if (asset.Category == ProjectsCategory)
                {
                    // A project image is uploaded before the project is saved, so it is not linked to it by id.
                    // It is public once a published project shows it as its image.
                    var idText = asset.Id.ToString();
                    isPublic = await _dbContext.Projects.AsNoTracking()
                        .AnyAsync(p => p.IsPublished && p.HeroImageUrl.Contains(idText), cancellationToken);
                    isAllowed = isPublic || isAdmin;
                }
                else if (asset.EntityType == "BlogPost" && asset.EntityId.HasValue)
                {
                    var post = await _dbContext.BlogPosts.AsNoTracking().FirstOrDefaultAsync(b => b.Id == asset.EntityId.Value, cancellationToken);
                    isPublic = post != null && post.IsPublished;
                    isAllowed = isPublic || isAdmin;
                }
                else if (asset.Category == "cv" || asset.Category == "profile" || asset.Category == "general")
                {
                    // Profile avatars, hero photos, and public CVs default to accessible
                    accessCanChange = false;
                    isAllowed = true;
                    isPublic = true;
                }
                else
                {
                    isAllowed = isAdmin;
                    isPublic = false;
                }
                break;
        }

        if (!isAllowed)
        {
            return null;
        }

        return new MediaFileResult
        {
            Id = asset.Id,
            Category = asset.Category,
            PhysicalPath = physicalPath,
            // From the stored file, not the database: older uploads kept whatever type the browser claimed.
            ContentType = MediaCategories.ContentTypeFor(asset.StorageRelativePath),
            // Older CV files keep the name they were uploaded with; new ones are named when they are saved.
            FileName = asset.FileName,
            IsPublic = isPublic,
            AccessCanChange = accessCanChange
        };
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var asset = await _dbContext.MediaAssets.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (asset == null)
        {
            return false;
        }

        var physicalPath = PhysicalPathOf(asset.StorageRelativePath);
        if (File.Exists(physicalPath))
        {
            try
            {
                File.Delete(physicalPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete physical file {Path} for asset {AssetId}", physicalPath, id);
            }
        }

        _dbContext.MediaAssets.Remove(asset);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await _activityLogger.LogAsync("MEDIA_DELETE", "Media", id.ToString(), $"Deleted {asset.FileName} ({asset.Category}).");
        return true;
    }
}
