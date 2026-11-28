using Microsoft.EntityFrameworkCore;
using Portfolio.API.Core.Entities;
using Portfolio.API.Features.Homepage;

namespace Portfolio.API.Core.Data;

/// <summary>
/// Fills a new database with the home page content (projects, experience, education, certifications, skills and the
/// page text) from the owner's CV. This happens once, on the first start of a new site; the database then remembers
/// that it was done, and every later start leaves the content alone. From then on the admin hub owns all of it.
///
/// Each list is only filled when it is empty, so nothing the owner already has is ever replaced or removed.
/// </summary>
public static class CvSeeder
{
    /// <summary>
    /// Marks a database that already got the CV data. The name is older than the run-once rule; it is kept so that
    /// databases seeded before it count as done.
    /// </summary>
    public const string SeededKey = "content_seed_version";

    public static async Task ApplyAsync(AppDbContext context, ILogger logger)
    {
        if (await context.SiteSettings.AnyAsync(s => s.Key == SeededKey)) return;

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;

        if (!await context.Projects.AnyAsync()) await context.Projects.AddRangeAsync(CvSeedData.Projects());
        if (!await context.Experiences.AnyAsync()) await context.Experiences.AddRangeAsync(CvSeedData.Experiences());
        if (!await context.Skills.AnyAsync()) await context.Skills.AddRangeAsync(CvSeedData.Skills());
        if (!await context.Educations.AnyAsync()) await context.Educations.AddRangeAsync(CvSeedData.Educations());
        if (!await context.Certifications.AnyAsync()) await context.Certifications.AddRangeAsync(CvSeedData.Certifications());

        if (!await context.SiteContents.AnyAsync())
        {
            var (photoUrl, cvUrl) = await ExistingMediaAsync(context);
            var json = SiteContentService.Serialize(HomepageContentDefaults.Create(photoUrl, cvUrl));
            await context.SiteContents.AddRangeAsync(
                new SiteContent { Key = SiteContentKeys.Published, Json = json },
                new SiteContent { Key = SiteContentKeys.Draft, Json = json });
        }

        await context.SiteSettings.AddAsync(new SiteSetting { Key = SeededKey, Value = DateTime.UtcNow.ToString("O") });

        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();

        logger.LogInformation("The home page content was filled in from the CV data. This only happens on a new database.");
    }

    /// <summary>The photo and CV file from the earlier editor's setting, if a database still has one.</summary>
    private static async Task<(string? PhotoUrl, string? CvUrl)> ExistingMediaAsync(AppDbContext context)
    {
        // The earlier editor kept them in one setting.
        var legacy = await context.SiteSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == "hero_photo_cv");
        if (!string.IsNullOrWhiteSpace(legacy?.Value))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(legacy.Value);
                var photo = doc.RootElement.TryGetProperty("photoUrl", out var p) ? p.GetString() : null;
                var cv = doc.RootElement.TryGetProperty("cvUrl", out var c) ? c.GetString() : null;
                return (Clean(photo), Clean(cv));
            }
            catch (System.Text.Json.JsonException)
            {
                // An unreadable old value is ignored.
            }
        }

        return (null, null);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
