using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;
using Portfolio.API.Features.Auth;

namespace Portfolio.API.IntegrationTests;

/// <summary>
/// CV downloads are labelled (likely human, unsure, bot), logged with that label, and a likely person's download emails
/// the owner, at most a set number of times a day.
/// </summary>
public class CvDownloadIntegrationTests : IClassFixture<MembersFactory>
{
    private const string Chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string OwnerEmail = "owner@example.com";

    private readonly MembersFactory _factory;

    public CvDownloadIntegrationTests(MembersFactory factory)
    {
        _factory = factory;
    }

    /// <summary>A test host with the owner's email set and the given daily alert limit, plus a signed-in admin.</summary>
    private sealed class Host : IAsyncDisposable
    {
        public required WebApplicationFactory<Program> App { get; init; }
        public required HttpClient Admin { get; init; }
        public List<string> Uploaded { get; } = new();

        public CapturingEmailSender Emails => App.Services.GetRequiredService<CapturingEmailSender>();

        public HttpClient Visitor() => App.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost:5065") });

        /// <summary>Uploads a new CV. Each test uses its own files, so the ten-minute repeat rule never mixes tests.</summary>
        public async Task<(string Url, Guid Id)> UploadCvAsync()
        {
            var pdf = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4\n% test\n"));
            pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            var response = await Admin.PostAsync("/api/media/upload", new MultipartFormDataContent
            {
                { pdf, "file", "cv.pdf" },
                { new StringContent("cv"), "category" },
                { new StringContent("Public"), "accessPolicy" }
            });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            var url = body.GetProperty("url").GetString()!;
            Uploaded.Add(url);
            return (url, body.GetProperty("id").GetGuid());
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var url in Uploaded) await Admin.DeleteAsync(url);
            await App.DisposeAsync();
        }
    }

    private async Task<Host> StartAsync(int dailyLimit = 100_000)
    {
        var app = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resend:OwnerEmail"] = OwnerEmail,
                ["Resend:NotifyFromAddress"] = "contact@example.com",
                ["Resend:SubjectPrefix"] = "[Test] ",
                ["CvDownloads:AlertDailyLimit"] = dailyLimit.ToString()
            })));

        var admin = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, BaseAddress = new Uri("http://localhost:5065") });
        var login = await admin.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = CustomWebApplicationFactory.AdminEmail,
            Password = CustomWebApplicationFactory.AdminPassword
        });
        login.EnsureSuccessStatusCode();
        return new Host { App = app, Admin = admin };
    }

    private static async Task<HttpResponseMessage> DownloadAsync(HttpClient client, string url, string? userAgent)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (userAgent != null) request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response;
    }

    private static async Task<List<CvDownload>> DownloadsSinceAsync(Host host, DateTime since)
    {
        using var scope = host.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.CvDownloads.AsNoTracking().Where(d => d.Timestamp >= since).OrderBy(d => d.Timestamp).ToListAsync();
    }

    private static async Task<List<ActivityLog>> LogsForAsync(Host host, Guid fileId)
    {
        using var scope = host.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ActivityLogs.AsNoTracking().Where(a => a.EntityId == fileId.ToString() && a.Action.StartsWith("CV_DOWNLOAD")).ToListAsync();
    }

    /// <summary>The alert goes out after the response, so give it a moment (also before saying none was sent).</summary>
    private static async Task<List<Infrastructure.Email.EmailMessage>> AlertsAsync(Host host, int expected)
    {
        if (expected == 0) await Task.Delay(500);
        for (var i = 0; i < 50; i++)
        {
            var alerts = host.Emails.Sent.Where(m => m.To == OwnerEmail && m.Subject.Contains("CV was downloaded")).ToList();
            if (alerts.Count >= expected) return alerts;
            await Task.Delay(100);
        }
        return host.Emails.Sent.Where(m => m.To == OwnerEmail && m.Subject.Contains("CV was downloaded")).ToList();
    }

    [Fact]
    public async Task A_Click_On_The_Home_Button_Is_Likely_Human_Logged_And_Emails_The_Owner()
    {
        await using var host = await StartAsync();
        var (url, id) = await host.UploadCvAsync();
        var since = DateTime.UtcNow.AddSeconds(-1);
        // The table has no file id and other tests add similar rows, so this download is found by its own User-Agent.
        var userAgent = $"{Chrome} Test/{Guid.NewGuid():N}";

        var response = await DownloadAsync(host.Visitor(), $"{url}?via=home", userAgent);

        Assert.Contains("noindex", string.Join(",", response.Headers.GetValues("X-Robots-Tag")));
        var download = Assert.Single(await DownloadsSinceAsync(host, since), d => d.UserAgent == userAgent);
        Assert.Equal(CvDownloadLabels.LikelyHuman, download.Label);
        Assert.Equal("home", download.Source);

        var log = Assert.Single(await LogsForAsync(host, id));
        Assert.Equal("CV_DOWNLOAD", log.Action);
        Assert.Equal("visitor", log.UserEmail);
        Assert.Contains("\"label\":\"likely-human\"", log.DetailsJson);

        var alert = Assert.Single(await AlertsAsync(host, 1));
        Assert.StartsWith("[Test] ", alert.Subject);
        Assert.Contains("Home page button", alert.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("?via=somewhere-else")]
    public async Task Opening_The_File_Directly_Is_Unsure_And_Sends_No_Email(string? query)
    {
        await using var host = await StartAsync();
        var (url, id) = await host.UploadCvAsync();

        await DownloadAsync(host.Visitor(), url + query, Chrome);

        var log = Assert.Single(await LogsForAsync(host, id));
        Assert.Equal("CV_DOWNLOAD", log.Action);
        Assert.Contains("\"label\":\"unsure\"", log.DetailsJson);
        Assert.Contains("\"source\":\"\"", log.DetailsJson);
        Assert.Empty(await AlertsAsync(host, 0));
    }

    [Theory]
    [InlineData("curl/8.4.0")]
    [InlineData("python-requests/2.31.0")]
    [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)")]
    [InlineData("WhatsApp/2.23.20.0")]
    [InlineData("")]
    public async Task A_Bot_Is_Logged_As_A_Bot_Not_Counted_And_Sends_No_Email(string userAgent)
    {
        await using var host = await StartAsync();
        var (url, id) = await host.UploadCvAsync();
        var since = DateTime.UtcNow.AddSeconds(-1);

        // Even with the button marker: a script can copy the link.
        await DownloadAsync(host.Visitor(), $"{url}?via=home", userAgent);

        var log = Assert.Single(await LogsForAsync(host, id));
        Assert.Equal("CV_DOWNLOAD_BOT", log.Action);
        Assert.Equal("bot", log.UserEmail);
        Assert.Contains("\"label\":\"bot\"", log.DetailsJson);
        Assert.Contains(await DownloadsSinceAsync(host, since), d => d.Label == CvDownloadLabels.Bot);
        Assert.Empty(await AlertsAsync(host, 0));
    }

    [Fact]
    public async Task The_Dashboard_Total_Leaves_Bots_Out()
    {
        await using var host = await StartAsync();
        var (url, _) = await host.UploadCvAsync();
        await DownloadAsync(host.Visitor(), url, "curl/8.4.0");

        var summary = await host.Admin.GetFromJsonAsync<JsonElement>("/api/telemetry/summary");

        var total = summary.GetProperty("totalCvDownloads").GetInt32();
        var human = summary.GetProperty("cvDownloadsLikelyHuman").GetInt32();
        var unsure = summary.GetProperty("cvDownloadsUnsure").GetInt32();
        Assert.Equal(human + unsure, total);
        Assert.True(summary.GetProperty("cvDownloadsBot").GetInt32() >= 1);
    }

    [Fact]
    public async Task A_Repeat_Within_Ten_Minutes_Is_Counted_Once()
    {
        await using var host = await StartAsync();
        var (url, id) = await host.UploadCvAsync();
        var visitor = host.Visitor();

        await DownloadAsync(visitor, $"{url}?via=home", Chrome);
        await DownloadAsync(visitor, $"{url}?via=home", Chrome);

        Assert.Single(await LogsForAsync(host, id));
        Assert.Single(await AlertsAsync(host, 1));
    }

    [Fact]
    public async Task The_Owner_Previewing_Their_Own_Cv_Is_Not_Counted()
    {
        await using var host = await StartAsync();
        var (url, id) = await host.UploadCvAsync();

        await DownloadAsync(host.Admin, $"{url}?via=home", Chrome);

        Assert.Empty(await LogsForAsync(host, id));
        Assert.Empty(await AlertsAsync(host, 0));
    }

    [Fact]
    public async Task Alerts_Stop_At_The_Daily_Limit_But_Downloads_Are_Still_Logged()
    {
        // The test database keeps earlier runs, so the limit allows exactly one more alert today.
        int humanToday;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var today = DateTime.UtcNow.Date;
            humanToday = await db.CvDownloads.CountAsync(d => d.Label == CvDownloadLabels.LikelyHuman && d.Timestamp >= today);
        }

        await using var host = await StartAsync(dailyLimit: humanToday + 1);
        var (first, firstId) = await host.UploadCvAsync();
        var (second, secondId) = await host.UploadCvAsync();

        await DownloadAsync(host.Visitor(), $"{first}?via=home", Chrome);
        await DownloadAsync(host.Visitor(), $"{second}?via=command-palette", Chrome);

        var alert = Assert.Single(await AlertsAsync(host, 2));
        Assert.Contains("last CV alert today", alert.Text);
        Assert.Single(await LogsForAsync(host, firstId));
        Assert.Single(await LogsForAsync(host, secondId));
    }

    [Fact]
    public async Task A_Limit_Of_Zero_Turns_The_Alerts_Off()
    {
        await using var host = await StartAsync(dailyLimit: 0);
        var (url, id) = await host.UploadCvAsync();

        await DownloadAsync(host.Visitor(), $"{url}?via=home", Chrome);

        Assert.Single(await LogsForAsync(host, id));
        Assert.Empty(await AlertsAsync(host, 0));
    }
}
