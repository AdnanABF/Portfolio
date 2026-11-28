using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Portfolio.API.Features.Auth;

namespace Portfolio.API.IntegrationTests;

/// <summary>
/// Where uploads go: one folder per kind of file (cv, photos, projects), created on the first upload, and only files
/// that suit their folder.
/// </summary>
public class MediaUploadIntegrationTests : IClassFixture<MembersFactory>
{
    private readonly MembersFactory _factory;

    public MediaUploadIntegrationTests(MembersFactory factory)
    {
        _factory = factory;
    }

    private static ByteArrayContent Png()
    {
        // The smallest valid PNG (1x1, transparent).
        var png = new ByteArrayContent(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII="));
        png.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return png;
    }

    private static ByteArrayContent Pdf()
    {
        var pdf = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4\n% test\n"));
        pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return pdf;
    }

    private static MultipartFormDataContent Form(HttpContent file, string fileName, string category) => new()
    {
        { file, "file", fileName },
        { new StringContent(category), "category" },
        { new StringContent("Inherit"), "accessPolicy" }
    };

    [Fact]
    public async Task The_First_Upload_Creates_Its_Folder_In_An_Empty_Uploads_Folder()
    {
        // A new server: the uploads folder (Storage:LocalPath) does not exist yet.
        var root = Path.Combine(Path.GetTempPath(), $"portfolio-uploads-{Guid.NewGuid():N}");
        Assert.False(Directory.Exists(root));

        var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:LocalPath"] = root })));
        var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, BaseAddress = new Uri("http://localhost:5065") });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = CustomWebApplicationFactory.AdminEmail,
            Password = CustomWebApplicationFactory.AdminPassword
        })).StatusCode);

        string? url = null;
        try
        {
            var response = await admin.PostAsync("/api/media/upload", Form(Png(), "cover.png", "projects"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            url = body.GetProperty("url").GetString()!;
            var id = body.GetProperty("id").GetGuid();

            // Saved in the projects folder under the configured uploads folder, and served back from there.
            var saved = Assert.Single(Directory.GetFiles(Path.Combine(root, "projects")));
            Assert.StartsWith(id.ToString(), Path.GetFileName(saved));
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
        }
        finally
        {
            if (url != null) await admin.DeleteAsync(url);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("project")]
    [InlineData("general")]
    [InlineData("../../etc")]
    [InlineData("")]
    public async Task An_Unknown_Folder_Is_Refused(string category)
    {
        var response = await _factory.Admin.PostAsync("/api/media/upload", Form(Png(), "cover.png", category));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("cv, photos or projects", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_File_Must_Suit_Its_Folder()
    {
        var pdfAsImage = await _factory.Admin.PostAsync("/api/media/upload", Form(Pdf(), "cover.pdf", "projects"));
        Assert.Equal(HttpStatusCode.BadRequest, pdfAsImage.StatusCode);
        Assert.Contains("image file", await pdfAsImage.Content.ReadAsStringAsync());

        var imageAsCv = await _factory.Admin.PostAsync("/api/media/upload", Form(Png(), "cv.png", "cv"));
        Assert.Equal(HttpStatusCode.BadRequest, imageAsCv.StatusCode);
        Assert.Contains("PDF", await imageAsCv.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_Upload_Without_A_File_Is_Refused()
    {
        var response = await _factory.Admin.PostAsync("/api/media/upload", new MultipartFormDataContent
        {
            { new StringContent("projects"), "category" }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_File_Is_Served_As_Its_Extension_Says_Not_As_The_Browser_Claimed()
    {
        // A script in a file named cover.png, sent as a web page: it must come back as a PNG the browser will not run.
        var html = new ByteArrayContent(Encoding.UTF8.GetBytes("<script>alert(1)</script>"));
        html.Headers.ContentType = new MediaTypeHeaderValue("text/html");
        // Public, as the admin hub uploads the profile photo, so a visitor can fetch it.
        var form = new MultipartFormDataContent
        {
            { html, "file", "cover.png" },
            { new StringContent("photos"), "category" },
            { new StringContent("Public"), "accessPolicy" }
        };
        var upload = await _factory.Admin.PostAsync("/api/media/upload", form);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var url = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString()!;
        try
        {
            var served = await _factory.NewClient().GetAsync(url);
            Assert.Equal("image/png", served.Content.Headers.ContentType?.MediaType);
            Assert.Contains("nosniff", served.Headers.GetValues("X-Content-Type-Options"));
        }
        finally
        {
            await _factory.Admin.DeleteAsync(url);
        }
    }

    [Fact]
    public async Task An_Svg_Is_Refused()
    {
        var svg = new ByteArrayContent(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"));
        svg.Headers.ContentType = new MediaTypeHeaderValue("image/svg+xml");

        var response = await _factory.Admin.PostAsync("/api/media/upload", Form(svg, "logo.svg", "photos"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
