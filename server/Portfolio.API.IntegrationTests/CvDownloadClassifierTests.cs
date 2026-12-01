using Portfolio.API.Core.Entities;
using Portfolio.API.Features.Telemetry;

namespace Portfolio.API.IntegrationTests;

/// <summary>How a CV download is labelled from its User-Agent and the button marker.</summary>
public class CvDownloadClassifierTests
{
    private const string Chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string Safari = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1";

    [Theory]
    [InlineData(Chrome, "home", CvDownloadLabels.LikelyHuman)]
    [InlineData(Safari, "command-palette", CvDownloadLabels.LikelyHuman)]
    [InlineData(Chrome, "", CvDownloadLabels.Unsure)]
    [InlineData("curl/8.4.0", "home", CvDownloadLabels.Bot)]
    [InlineData("Wget/1.21", "", CvDownloadLabels.Bot)]
    [InlineData("python-requests/2.31.0", "", CvDownloadLabels.Bot)]
    [InlineData("Go-http-client/2.0", "", CvDownloadLabels.Bot)]
    [InlineData("axios/1.6.0", "", CvDownloadLabels.Bot)]
    [InlineData("Mozilla/5.0 (compatible; bingbot/2.0)", "", CvDownloadLabels.Bot)]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 HeadlessChrome/131.0.0.0 Safari/537.36", "home", CvDownloadLabels.Bot)]
    [InlineData("TelegramBot (like TwitterBot)", "", CvDownloadLabels.Bot)]
    [InlineData("", "home", CvDownloadLabels.Bot)]
    [InlineData("   ", "", CvDownloadLabels.Bot)]
    public void Labels_A_Download(string userAgent, string source, string expected)
    {
        Assert.Equal(expected, CvDownloadClassifier.Classify(userAgent, source));
    }

    [Theory]
    [InlineData("home", "home")]
    [InlineData(" HOME ", "home")]
    [InlineData("command-palette", "command-palette")]
    [InlineData("resume", "")]
    [InlineData("anything", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Only_The_Sites_Own_Buttons_Count_As_A_Source(string? via, string expected)
    {
        Assert.Equal(expected, CvDownloadClassifier.NormalizeSource(via));
    }
}
