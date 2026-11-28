using FluentValidation;
using Microsoft.AspNetCore.Http;

namespace Portfolio.API.Features.Media;

/// <summary>
/// The folders uploads go into, and which files each one takes. Every kind of file has its own folder under the
/// uploads folder (Storage:LocalPath), created on its first upload. The list is fixed on purpose: a category typed by
/// hand could otherwise make a new folder, and a misspelt one ("project") would miss the rules that depend on it,
/// such as project images becoming public with their project.
/// </summary>
public static class MediaCategories
{
    public const string Cv = MediaService.CvCategory;
    public const string Photos = "photos";
    public const string Projects = MediaService.ProjectsCategory;

    // SVG is left out on purpose: an SVG file can carry script, and the image optimiser refuses it anyway.
    private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".webp", ".gif" };

    /// <summary>
    /// The type each file is served as, decided by the server from the extension. The type the browser sent with the
    /// upload is never trusted: a file named cover.png sent as text/html must not come back as a web page.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> ContentTypes = new Dictionary<string, string>
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".pdf"] = "application/pdf",
        [".svg"] = "image/svg+xml", // only for files uploaded before SVG was refused
    };

    /// <summary>The type to serve a stored file as. Anything unknown is a plain download, never something a browser runs.</summary>
    public static string ContentTypeFor(string fileNameOrPath) =>
        ContentTypes.TryGetValue(Path.GetExtension(fileNameOrPath).ToLowerInvariant(), out var type) ? type : "application/octet-stream";

    /// <summary>Each folder and the file extensions it accepts.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Extensions = new Dictionary<string, string[]>
    {
        [Cv] = new[] { ".pdf" },
        [Photos] = ImageExtensions,
        [Projects] = ImageExtensions,
    };

    /// <summary>The category as it is stored (lower case, trimmed), or null when it is not one of the folders.</summary>
    public static string? Normalize(string? category)
    {
        var value = category?.Trim().ToLowerInvariant();
        return value != null && Extensions.ContainsKey(value) ? value : null;
    }
}

public class MediaUploadValidator : AbstractValidator<IFormFile>
{
    private static readonly string[] AllowedExtensions = { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".pdf" };
    private const long MaxFileSize = 15 * 1024 * 1024; // 15 MB

    public MediaUploadValidator()
    {
        RuleFor(x => x)
            .NotNull().WithMessage("File is required.")
            .Must(x => x != null && x.Length > 0).WithMessage("File cannot be empty.")
            .Must(x => x != null && x.Length <= MaxFileSize).WithMessage("File size exceeds maximum allowed size (15 MB).")
            .Must(x =>
            {
                if (x == null) return false;
                var ext = Path.GetExtension(x.FileName).ToLowerInvariant();
                return AllowedExtensions.Contains(ext);
            }).WithMessage("File format not supported. Allowed formats: PNG, JPG, JPEG, WEBP, GIF, PDF.");
    }
}

/// <summary>An upload as a whole: the file itself, a known folder, and a file that suits that folder.</summary>
public class MediaUploadRequestValidator : AbstractValidator<MediaUploadRequest>
{
    public MediaUploadRequestValidator()
    {
        RuleFor(x => x.File).NotNull().WithMessage("File is required.").SetValidator(new MediaUploadValidator());

        RuleFor(x => x.Category)
            .Must(c => MediaCategories.Normalize(c) != null)
            .WithMessage("Choose where the file belongs: cv, photos or projects.");

        RuleFor(x => x)
            .Must(FitsItsFolder)
            .When(x => x.File != null && MediaCategories.Normalize(x.Category) != null)
            .WithName("File")
            .WithMessage(x => MediaCategories.Normalize(x.Category) == MediaCategories.Cv
                ? "The CV must be a PDF file."
                : "Choose an image file (PNG, JPG, WEBP or GIF).");
    }

    private static bool FitsItsFolder(MediaUploadRequest request)
    {
        var extension = Path.GetExtension(request.File.FileName).ToLowerInvariant();
        return MediaCategories.Extensions[MediaCategories.Normalize(request.Category)!].Contains(extension);
    }
}
