using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Portfolio.API.Features.Projects;

namespace Portfolio.API.IntegrationTests;

/// <summary>
/// Project images: who may see an uploaded image, and that a project's image must be a file on this site.
/// </summary>
public class ProjectImageIntegrationTests : IClassFixture<MembersFactory>
{
    private readonly MembersFactory _factory;

    public ProjectImageIntegrationTests(MembersFactory factory)
    {
        _factory = factory;
    }

    /// <summary>Uploads a tiny PNG the way the admin hub's project form does: category "projects", no project id yet.</summary>
    private static async Task<string> UploadProjectImageAsync(HttpClient admin)
    {
        // The smallest valid PNG (1x1, transparent).
        var png = new ByteArrayContent(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII="));
        png.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var response = await admin.PostAsync("/api/media/upload", new MultipartFormDataContent
        {
            { png, "file", "cover.png" },
            { new StringContent("projects"), "category" },
            { new StringContent("Inherit"), "accessPolicy" }
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString()!;
    }

    private static ProjectUpsertDto ProjectWith(string slug, string imageUrl, bool published) => new()
    {
        Slug = slug,
        Title = "Image test project",
        HeroImageUrl = imageUrl,
        IsPublished = published
    };

    [Fact]
    public async Task A_Project_Image_Is_Public_Exactly_While_A_Published_Project_Shows_It()
    {
        var admin = _factory.Admin;
        var anonymous = _factory.NewClient();
        var imageUrl = await UploadProjectImageAsync(admin);
        var slug = $"image-project-{Guid.NewGuid():N}";
        Guid? projectId = null;
        try
        {
            // Not used by any project yet: only admins see it (so the form can show a preview).
            Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(imageUrl)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(imageUrl)).StatusCode);

            // Shown by a draft: still private.
            var created = await admin.PostAsJsonAsync("/api/projects", ProjectWith(slug, imageUrl, published: false));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            projectId = (await created.Content.ReadFromJsonAsync<ProjectDto>())!.Id;
            Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(imageUrl)).StatusCode);

            // Published: every visitor gets it, and caches keep it only briefly because that can change.
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/projects/{projectId}", ProjectWith(slug, imageUrl, published: true))).StatusCode);
            var visible = await anonymous.GetAsync(imageUrl);
            Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
            Assert.Equal("image/png", visible.Content.Headers.ContentType?.MediaType);
            Assert.Equal(TimeSpan.FromSeconds(300), visible.Headers.CacheControl?.MaxAge);

            // Back to draft: private again.
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/projects/{projectId}", ProjectWith(slug, imageUrl, published: false))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(imageUrl)).StatusCode);
        }
        finally
        {
            if (projectId != null) await admin.DeleteAsync($"/api/projects/{projectId}");
            await admin.DeleteAsync(imageUrl);
        }
    }

    [Theory]
    [InlineData("https://example.com/cover.png")]
    [InlineData("javascript:alert(1)")]
    public async Task A_Project_Image_Must_Be_A_File_On_This_Site(string imageUrl)
    {
        var admin = _factory.Admin;

        var response = await admin.PostAsJsonAsync("/api/projects", ProjectWith($"bad-image-{Guid.NewGuid():N}", imageUrl, published: false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("HeroImageUrl", await response.Content.ReadAsStringAsync());
    }
}
