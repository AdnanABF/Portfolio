using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;
using Portfolio.API.Features.Homepage;

namespace Portfolio.API.IntegrationTests;

/// <summary>
/// The home page content the API fills in from the owner's CV: what a new database gets, and that it happens only
/// once, so later starts never replace what the owner edited in the admin hub.
/// Needs the test database (TEST_CONNECTION_STRING).
/// </summary>
public class CvSeederTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public CvSeederTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    /// <summary>Puts the test database back to "never seeded": no CV content and no marker.</summary>
    private static async Task EmptyContentAsync(AppDbContext db)
    {
        db.Projects.RemoveRange(await db.Projects.ToListAsync());
        db.Experiences.RemoveRange(await db.Experiences.ToListAsync());
        db.Skills.RemoveRange(await db.Skills.ToListAsync());
        db.Educations.RemoveRange(await db.Educations.ToListAsync());
        db.Certifications.RemoveRange(await db.Certifications.ToListAsync());
        db.SiteContents.RemoveRange(await db.SiteContents.ToListAsync());
        db.SiteSettings.RemoveRange(await db.SiteSettings.Where(s => s.Key == CvSeeder.SeededKey).ToListAsync());
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task The_Database_Holds_The_Whole_CV_With_The_Skills_Grouped_As_In_The_CV()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Rows left behind by other test classes would stop the lists from being filled.
        await EmptyContentAsync(db);
        await CvSeeder.ApplyAsync(db, NullLogger.Instance);

        var skills = await db.Skills.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
        var categories = skills.Select(s => s.Category).Distinct().ToList();
        Assert.Equal(
            ["Languages", ".NET & Backend", "Frontend", "Identity & Security", "Cloud & DevOps", "Databases & Caching", "Testing & Quality", "Tools", "AI-Assisted Development"],
            categories);
        Assert.Contains(skills, s => s.Category == "Identity & Security" && s.Name == "SAML");
        Assert.Contains(skills, s => s.Category == "Cloud & DevOps" && s.Name == "GitHub Actions");
        Assert.All(skills, s => Assert.True(s.IsVisible));

        var experience = await db.Experiences.AsNoTracking().OrderBy(e => e.SortOrder).ToListAsync();
        Assert.Equal(3, experience.Count);
        Assert.Contains("Frappe", experience[0].Achievements[0]);
        Assert.Equal("Skien Software Lab", experience[2].Company);

        var slugs = await db.Projects.AsNoTracking().OrderBy(p => p.SortOrder).Select(p => p.Slug).ToListAsync();
        Assert.Equal(["viralippurath-family", "gramahub", "vacabook"], slugs);

        // Only the project with a real screenshot has an image; the others get a designed cover on the site.
        var withImages = await db.Projects.AsNoTracking().Where(p => p.HeroImageUrl != "").Select(p => p.Slug).ToListAsync();
        Assert.Equal(["viralippurath-family"], withImages);

        var published = SiteContentService.Parse((await db.SiteContents.AsNoTracking().SingleAsync(c => c.Key == SiteContentKeys.Published)).Json);
        Assert.Equal("Jahra, Kuwait", published.Location.Address);
        Assert.DoesNotContain(published.About.Cards, c => c.Title is "Education" or "Certifications" or "Languages");
        Assert.Contains(published.Sections, x => x.Id == "education");
        Assert.Contains(published.Sections, x => x.Id == "certifications");

        var education = await db.Educations.AsNoTracking().ToListAsync();
        Assert.Contains(education, e => e.Qualification.StartsWith("Bachelor of Technology") && e.Period == "2018 - 2022");

        var certifications = await db.Certifications.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync();
        Assert.Equal(["IBM", "TestDome", "Virtual Cyber Labs"], certifications.Select(c => c.Issuer));
        Assert.Equal("January 2026", certifications[0].IssuedOn);

        Assert.True(await db.SiteSettings.AnyAsync(s => s.Key == CvSeeder.SeededKey));
    }

    [Fact]
    public async Task Once_Seeded_Later_Starts_Never_Replace_Or_Remove_Anything()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await CvSeeder.ApplyAsync(db, NullLogger.Instance);

        // The owner edits a CV project (including its image), adds a project and a skill, and removes all experience.
        var project = await db.Projects.SingleAsync(p => p.Slug == "gramahub");
        var originalTitle = project.Title;
        var originalImage = project.HeroImageUrl;
        project.Title = "Edited title";
        project.HeroImageUrl = "/api/media/00000000-0000-0000-0000-000000000123";
        var added = new Project { Slug = $"added-{Guid.NewGuid():N}", Title = "Added project" };
        var skill = new Skill { Category = "Spoken Languages", Name = $"Added-{Guid.NewGuid():N}", SortOrder = 999 };
        db.Projects.Add(added);
        db.Skills.Add(skill);
        db.Experiences.RemoveRange(await db.Experiences.ToListAsync());
        await db.SaveChangesAsync();
        try
        {
            await CvSeeder.ApplyAsync(db, NullLogger.Instance);

            var after = await db.Projects.AsNoTracking().SingleAsync(p => p.Slug == "gramahub");
            Assert.Equal("Edited title", after.Title);
            Assert.Equal("/api/media/00000000-0000-0000-0000-000000000123", after.HeroImageUrl);
            Assert.True(await db.Projects.AnyAsync(p => p.Id == added.Id));
            Assert.True(await db.Skills.AnyAsync(s => s.Id == skill.Id));
            // An emptied list stays empty: the CV is not put back.
            Assert.False(await db.Experiences.AnyAsync());
        }
        finally
        {
            project.Title = originalTitle;
            project.HeroImageUrl = originalImage;
            db.Projects.Remove(added);
            db.Skills.Remove(skill);
            db.Experiences.AddRange(CvSeedData.Experiences());
            await db.SaveChangesAsync();
        }
    }
}
