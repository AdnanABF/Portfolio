using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Portfolio.API.Features.Auth;
using Portfolio.API.Infrastructure.Logging;
using Portfolio.API.Infrastructure.Visitors;

namespace Portfolio.API.IntegrationTests;

/// <summary>
/// The IP location database is downloaded to the uploads volume, checked, and swapped in; a failed or broken download
/// keeps the current file. The download is faked, and the database is a tiny hand-built file, so no network is used.
/// </summary>
public sealed class GeoIpDatabaseTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"geoip-test-{Guid.NewGuid():N}");
    private string DatabaseFile => Path.Combine(_folder, "geo", "dbip-city-lite.mmdb");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task A_Missing_Database_Is_Downloaded_Checked_And_Used()
    {
        var server = new FakeDownloads(_ => (HttpStatusCode.OK, Gzip(TinyCityDatabase())));
        using var lookup = NewLookup();
        var updater = NewUpdater(lookup, server, new FakeSystemLog());

        Assert.True(await updater.UpdateIfStaleAsync(CancellationToken.None));

        Assert.True(File.Exists(DatabaseFile));
        Assert.False(File.Exists(DatabaseFile + ".download"));
        Assert.Contains(DateTime.UtcNow.ToString("yyyy-MM"), Assert.Single(server.Requested));
        // The tiny database knows no addresses, but it opens and answers.
        Assert.Equal(IpLocation.Unknown, lookup.Lookup("8.8.8.8"));
    }

    [Fact]
    public async Task Last_Months_File_Is_Used_When_This_Months_Is_Not_Out_Yet()
    {
        var thisMonth = DateTime.UtcNow.ToString("yyyy-MM");
        var server = new FakeDownloads(url => url.Contains(thisMonth)
            ? (HttpStatusCode.NotFound, Array.Empty<byte>())
            : (HttpStatusCode.OK, Gzip(TinyCityDatabase())));
        using var lookup = NewLookup();

        Assert.True(await NewUpdater(lookup, server, new FakeSystemLog()).UpdateIfStaleAsync(CancellationToken.None));

        Assert.Equal(2, server.Requested.Count);
        Assert.True(File.Exists(DatabaseFile));
    }

    [Fact]
    public async Task A_Broken_Download_Keeps_The_Current_File()
    {
        var current = TinyCityDatabase();
        Directory.CreateDirectory(Path.GetDirectoryName(DatabaseFile)!);
        File.WriteAllBytes(DatabaseFile, current);
        File.SetLastWriteTimeUtc(DatabaseFile, DateTime.UtcNow.AddDays(-40));
        var server = new FakeDownloads(_ => (HttpStatusCode.OK, Gzip(Encoding.ASCII.GetBytes("not a database"))));
        var systemLog = new FakeSystemLog();
        using var lookup = NewLookup();

        Assert.False(await NewUpdater(lookup, server, systemLog).UpdateIfStaleAsync(CancellationToken.None));

        Assert.Equal(current, File.ReadAllBytes(DatabaseFile));
        Assert.False(File.Exists(DatabaseFile + ".download"));
        Assert.Single(systemLog.Warnings);
    }

    [Fact]
    public async Task A_Recent_File_Is_Not_Downloaded_Again()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabaseFile)!);
        File.WriteAllBytes(DatabaseFile, TinyCityDatabase());
        var server = new FakeDownloads(_ => (HttpStatusCode.OK, Gzip(TinyCityDatabase())));
        using var lookup = NewLookup();

        Assert.False(await NewUpdater(lookup, server, new FakeSystemLog()).UpdateIfStaleAsync(CancellationToken.None));

        Assert.Empty(server.Requested);
    }

    [Fact]
    public async Task A_Newer_File_Replaces_One_That_Is_In_Use()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabaseFile)!);
        File.WriteAllBytes(DatabaseFile, TinyCityDatabase("Old-City"));
        File.SetLastWriteTimeUtc(DatabaseFile, DateTime.UtcNow.AddDays(-40));
        using var lookup = NewLookup();
        lookup.Lookup("8.8.8.8"); // opens the old file, as a running API would have
        var server = new FakeDownloads(_ => (HttpStatusCode.OK, Gzip(TinyCityDatabase("New-City"))));

        Assert.True(await NewUpdater(lookup, server, new FakeSystemLog()).UpdateIfStaleAsync(CancellationToken.None));

        Assert.Contains("New-City", Encoding.ASCII.GetString(File.ReadAllBytes(DatabaseFile)));
        Assert.Equal(IpLocation.Unknown, lookup.Lookup("8.8.8.8"));
    }

    [Fact]
    public void Without_The_File_Every_Location_Is_Unknown()
    {
        using var lookup = NewLookup();

        Assert.Equal(IpLocation.Unknown, lookup.Lookup("8.8.8.8"));
        Assert.Equal(IpLocation.Unknown, lookup.Lookup("not an address"));
    }

    [Fact]
    public void By_Default_The_File_Lives_In_The_Uploads_Folder()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:LocalPath"] = _folder })
            .Build();

        var path = GeoIpOptions.ResolvePath(new GeoIpOptions(), configuration, new TestEnvironment(Path.GetTempPath()));

        Assert.Equal(DatabaseFile, path);
    }

    private DbIpLocationLookup NewLookup() => new(
        Options.Create(new GeoIpOptions { DatabasePath = DatabaseFile }),
        new ConfigurationBuilder().Build(),
        new TestEnvironment(_folder),
        NullLogger<DbIpLocationLookup>.Instance);

    private static GeoIpDatabaseUpdater NewUpdater(DbIpLocationLookup lookup, FakeDownloads server, FakeSystemLog systemLog) => new(
        lookup,
        server,
        systemLog,
        Options.Create(new GeoIpOptions()),
        NullLogger<GeoIpDatabaseUpdater>.Instance);

    private static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest)) gzip.Write(data);
        return output.ToArray();
    }

    /// <summary>
    /// The smallest valid MaxMind-format database: one search-tree node whose records both mean "not found", no data,
    /// and the metadata a reader requires. Built here so the tests need neither the real 130 MB file nor a network.
    /// </summary>
    private static byte[] TinyCityDatabase(string databaseType = "Test-City")
    {
        var file = new MemoryStream();
        file.Write([0, 0, 1, 0, 0, 1]);          // node 0: left and right 24-bit records = node count (1), "not found"
        file.Write(new byte[16]);                 // separator before the (empty) data section
        file.Write([0xAB, 0xCD, 0xEF]);
        file.Write("MaxMind.com"u8);              // start of the metadata
        file.WriteByte(0xE8);                     // map with 8 entries
        Text(file, "node_count"); file.Write([0xC1, 1]);            // uint32 1
        Text(file, "record_size"); file.Write([0xA1, 24]);          // uint16 24
        Text(file, "ip_version"); file.Write([0xA1, 4]);            // uint16 4
        Text(file, "database_type"); Text(file, databaseType);
        Text(file, "languages"); file.Write([0x00, 0x04]);          // empty array
        Text(file, "binary_format_major_version"); file.Write([0xA1, 2]);
        Text(file, "binary_format_minor_version"); file.Write([0xA0]);
        Text(file, "build_epoch"); file.Write([0x00, 0x02]);        // uint64 0
        return file.ToArray();

        static void Text(Stream s, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            s.WriteByte((byte)(0x40 | bytes.Length));                // UTF-8 string, length under 29
            s.Write(bytes);
        }
    }

    private sealed class FakeDownloads(Func<string, (HttpStatusCode Status, byte[] Body)> respond) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Requested { get; } = new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requested.Add(url);
            var (status, body) = respond(url);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
        }
    }

    private sealed class FakeSystemLog : ISystemLogWriter
    {
        public List<string> Warnings { get; } = new();

        public Task WarnAsync(string message, string? path = null, string? httpMethod = null, int? statusCode = null, string? ipAddress = null)
        {
            Warnings.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class TestEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

/// <summary>Nothing in the uploads folder can be fetched by its path; files are only served through their media record.</summary>
public class UploadsFolderIsNotServedTests : IClassFixture<MembersFactory>
{
    private readonly MembersFactory _factory;

    public UploadsFolderIsNotServedTests(MembersFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/uploads/geo/dbip-city-lite.mmdb")]
    [InlineData("/geo/dbip-city-lite.mmdb")]
    [InlineData("/api/media/geo/dbip-city-lite.mmdb")]
    [InlineData("/api/media/uploads/geo/dbip-city-lite.mmdb")]
    [InlineData("/api/media/..%2Fgeo%2Fdbip-city-lite.mmdb")]
    public async Task The_Location_Database_Cannot_Be_Fetched_Even_By_An_Admin(string path)
    {
        var admin = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, BaseAddress = new Uri("http://localhost:5065") });
        var login = await admin.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = CustomWebApplicationFactory.AdminEmail,
            Password = CustomWebApplicationFactory.AdminPassword
        });
        login.EnsureSuccessStatusCode();

        var response = await admin.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
