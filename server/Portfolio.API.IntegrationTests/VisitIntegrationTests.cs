using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;
using Portfolio.API.Features.Auth;
using Portfolio.API.Infrastructure.Visitors;

namespace Portfolio.API.IntegrationTests;

/// <summary>
/// Page views sent by the website are saved with location, device and a bot label; the owner's own views, the admin
/// area and a quick reload are not. The admin visits list shows them with totals. Every test uses its own page paths,
/// because the test database keeps visits from earlier runs.
/// </summary>
public class VisitIntegrationTests : IClassFixture<MembersFactory>, IAsyncLifetime
{
    private const string Chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private readonly MembersFactory _factory;
    private WebApplicationFactory<Program> _app = default!;
    private HttpClient _admin = default!;

    public VisitIntegrationTests(MembersFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _app = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IIpLocationLookup>();
            services.AddSingleton<IIpLocationLookup, KuwaitLookup>();
        }));
        _admin = NewClient();
        var login = await _admin.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = CustomWebApplicationFactory.AdminEmail,
            Password = CustomWebApplicationFactory.AdminPassword
        });
        login.EnsureSuccessStatusCode();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private HttpClient NewClient() => _app.CreateClient(new WebApplicationFactoryClientOptions
    {
        HandleCookies = true,
        BaseAddress = new Uri("http://localhost:5065")
    });

    private static string UniquePath() => $"/projects/visit-test-{Guid.NewGuid():N}";

    private static async Task<HttpResponseMessage> PingAsync(HttpClient client, string path, string userAgent = Chrome, string? referrer = null, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/telemetry/visit")
        {
            Content = JsonContent.Create(new { path, referrer })
        };
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        foreach (var (name, value) in headers) request.Headers.TryAddWithoutValidation(name, value);
        return await client.SendAsync(request);
    }

    private async Task<List<VisitorAnalytic>> VisitsAtAsync(string path)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.VisitorAnalytics.AsNoTracking().Where(v => v.Path == path).ToListAsync();
    }

    [Fact]
    public async Task A_Page_View_Is_Saved_With_Location_And_Device()
    {
        var path = UniquePath();

        var response = await PingAsync(NewClient(), path, Chrome, "https://www.google.com/",
            ("Sec-CH-UA-Platform", "\"Windows\""), ("Sec-CH-UA-Platform-Version", "\"15.0.0\""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var visit = Assert.Single(await VisitsAtAsync(path));
        Assert.Equal(VisitLabels.Human, visit.Label);
        Assert.Equal("https://www.google.com/", visit.Referrer);
        Assert.Equal("KW", visit.CountryCode);
        Assert.Equal("Al Asimah", visit.Region);
        Assert.Equal("Kuwait City", visit.City);
        Assert.Equal("Chrome", visit.Browser);
        Assert.Equal("131", visit.BrowserVersion);
        Assert.Equal("Windows 11", visit.Os);
        Assert.Equal(DeviceTypes.Desktop, visit.DeviceType);
        Assert.Equal(Chrome, visit.UserAgent);
    }

    [Fact]
    public async Task A_Crawler_That_Runs_The_Page_Is_Saved_As_A_Bot()
    {
        var path = UniquePath();

        await PingAsync(NewClient(), path, "Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)");

        var visit = Assert.Single(await VisitsAtAsync(path));
        Assert.Equal(VisitLabels.Bot, visit.Label);
        Assert.Equal(DeviceTypes.Bot, visit.DeviceType);
    }

    [Fact]
    public async Task A_Reload_Within_Seconds_Is_One_View_But_Another_Person_Counts()
    {
        var path = UniquePath();
        var visitor = NewClient();

        await PingAsync(visitor, path);
        await PingAsync(visitor, path);
        await PingAsync(visitor, path, $"{Chrome} Other/{Guid.NewGuid():N}");

        Assert.Equal(2, (await VisitsAtAsync(path)).Count);
    }

    [Fact]
    public async Task The_Owners_Own_Views_And_The_Admin_Area_Are_Not_Saved()
    {
        var path = UniquePath();
        var adminPath = $"/admin/visit-test-{Guid.NewGuid():N}";

        Assert.Equal(HttpStatusCode.OK, (await PingAsync(_admin, path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PingAsync(NewClient(), adminPath)).StatusCode);

        Assert.Empty(await VisitsAtAsync(path));
        Assert.Empty(await VisitsAtAsync(adminPath));
    }

    [Theory]
    [InlineData("https://www.google.com/search?q=adnan#results", "https://www.google.com/search")]
    [InlineData("https://www.linkedin.com/", "https://www.linkedin.com/")]
    [InlineData("javascript:alert(1)", "")]
    [InlineData("not an address", "")]
    public async Task An_Outside_Referrer_Is_Saved_Without_Its_Query(string referrer, string expected)
    {
        var path = UniquePath();

        await PingAsync(NewClient(), path, Chrome, referrer);

        Assert.Equal(expected, Assert.Single(await VisitsAtAsync(path)).Referrer);
    }

    [Theory]
    [InlineData("?token=SECRET")]
    [InlineData("#token=SECRET")]
    [InlineData("?uid=1&token=SECRET#top")]
    public async Task A_Page_Path_Is_Saved_Without_Its_Query_Or_Fragment(string suffix)
    {
        // The website sends the bare path, but a hand-made request could add a one-time token; it must not be stored.
        var path = UniquePath();

        await PingAsync(NewClient(), path + suffix);

        var visit = Assert.Single(await VisitsAtAsync(path));
        Assert.DoesNotContain("SECRET", visit.Path);
    }

    [Fact]
    public async Task A_Referrer_From_This_Site_Is_Not_Saved()
    {
        var path = UniquePath();

        // The browser names the site in Origin on every same-site POST; a referrer from the same site is internal
        // navigation, and its address could carry a one-time token.
        await PingAsync(NewClient(), path, Chrome, "https://site.example/reset-password?token=SECRET",
            ("Origin", "https://site.example"));

        Assert.Equal("", Assert.Single(await VisitsAtAsync(path)).Referrer);
    }

    [Theory]
    [InlineData("")]
    [InlineData("projects")]
    [InlineData("https://example.com/")]
    [InlineData("//example.com/")]
    public async Task A_Path_That_Is_Not_A_Page_On_This_Site_Is_Refused(string path)
    {
        var response = await PingAsync(NewClient(), path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_Visits_List_Shows_Visits_With_Totals_And_Filters_By_People_Or_Bots()
    {
        var marker = $"visit-list-{Guid.NewGuid():N}";
        var page = $"/projects/{marker}";
        await PingAsync(NewClient(), page);
        await PingAsync(NewClient(), page, $"{Chrome} Other/{Guid.NewGuid():N}");
        await PingAsync(NewClient(), page, "Mozilla/5.0 (compatible; bingbot/2.0)");

        var all = await _admin.GetFromJsonAsync<JsonElement>($"/api/telemetry/visits?search={marker}");
        Assert.Equal(3, all.GetProperty("totalCount").GetInt32());
        var summary = all.GetProperty("summary");
        Assert.Equal(3, summary.GetProperty("views").GetInt32());
        Assert.Equal(2, summary.GetProperty("humanViews").GetInt32());
        Assert.Equal(1, summary.GetProperty("botViews").GetInt32());
        Assert.Equal(2, summary.GetProperty("uniqueVisitors").GetInt32());
        var topPage = Assert.Single(summary.GetProperty("topPages").EnumerateArray());
        Assert.Equal(page, topPage.GetProperty("name").GetString());
        Assert.Equal(2, topPage.GetProperty("count").GetInt32());
        Assert.Equal("Kuwait", summary.GetProperty("topCountries")[0].GetProperty("name").GetString());

        var item = all.GetProperty("items")[0];
        Assert.Equal("Kuwait", item.GetProperty("countryName").GetString());
        Assert.Equal("Kuwait City", item.GetProperty("city").GetString());

        var bots = await _admin.GetFromJsonAsync<JsonElement>($"/api/telemetry/visits?search={marker}&label=bot");
        Assert.Equal(1, bots.GetProperty("totalCount").GetInt32());
        Assert.Equal("bot", bots.GetProperty("items")[0].GetProperty("label").GetString());
        // The summary still shows people and bots, so the filter does not hide the totals.
        Assert.Equal(3, bots.GetProperty("summary").GetProperty("views").GetInt32());
    }

    [Theory]
    [InlineData("?label=robots")]
    [InlineData("?pageSize=7")]
    [InlineData("?page=0")]
    [InlineData("?from=2026-02-01&to=2026-01-01")]
    public async Task A_Bad_Visits_Query_Is_Refused(string query)
    {
        var response = await _admin.GetAsync($"/api/telemetry/visits{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Only_Admins_Can_See_Visits()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/telemetry/visits")).StatusCode);

        var member = NewClient();
        var login = await member.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = CustomWebApplicationFactory.RegularUserEmail,
            Password = CustomWebApplicationFactory.RegularUserPassword
        });
        login.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/telemetry/visits")).StatusCode);
    }
}
