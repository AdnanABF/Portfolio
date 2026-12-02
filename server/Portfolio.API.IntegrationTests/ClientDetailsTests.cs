using Microsoft.AspNetCore.Http;
using Portfolio.API.Infrastructure.Visitors;

namespace Portfolio.API.IntegrationTests;

/// <summary>What the API reads about a visitor's browser, system and device from the User-Agent and client hints.</summary>
public class ClientDetailsTests
{
    private const string ChromeWindows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string ChromeAndroid = "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";
    private const string ChromeAndroidTablet = "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string SafariIphone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1";
    private const string SafariIpad = "Mozilla/5.0 (iPad; CPU OS 17_4 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Mobile/15E148 Safari/604.1";
    private const string FirefoxMac = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10.15; rv:133.0) Gecko/20100101 Firefox/133.0";

    private sealed class NoLocation : IIpLocationLookup
    {
        public IpLocation Lookup(string? ipAddress) => IpLocation.Unknown;
    }

    private static readonly ClientDetailsReader Reader = new(new NoLocation());

    private static HeaderDictionary Hints(params (string Name, string Value)[] hints)
    {
        var headers = new HeaderDictionary();
        foreach (var (name, value) in hints) headers[name] = value;
        return headers;
    }

    [Fact]
    public void A_Desktop_Browser_Is_Read_From_The_User_Agent()
    {
        var client = Reader.ReadDevice(ChromeWindows);

        Assert.False(client.IsAutomated);
        Assert.Equal("Chrome", client.Browser);
        Assert.Equal("131", client.BrowserVersion);
        Assert.Equal("Windows 10", client.Os);
        Assert.Equal(DeviceTypes.Desktop, client.DeviceType);
        Assert.Equal("", client.DeviceModel);
        Assert.Equal("Chrome 131 on Windows 10", client.DeviceSummary());
    }

    [Fact]
    public void Windows_11_Is_Told_Apart_By_The_Platform_Hint()
    {
        var client = Reader.ReadDevice(ChromeWindows, Hints(("Sec-CH-UA-Platform", "\"Windows\""), ("Sec-CH-UA-Platform-Version", "\"15.0.0\"")));

        Assert.Equal("Windows 11", client.Os);
    }

    [Fact]
    public void An_Android_Phone_Gets_Its_Model_And_Real_Version_From_The_Hints()
    {
        var client = Reader.ReadDevice(ChromeAndroid, Hints(
            ("Sec-CH-UA-Mobile", "?1"),
            ("Sec-CH-UA-Model", "\"Pixel 8\""),
            ("Sec-CH-UA-Platform", "\"Android\""),
            ("Sec-CH-UA-Platform-Version", "\"14.0.0\"")));

        Assert.Equal(DeviceTypes.Mobile, client.DeviceType);
        Assert.Equal("Pixel 8", client.DeviceModel);
        Assert.Equal("Android 14", client.Os);
        Assert.Equal("Chrome 131 on Android 14 (Pixel 8)", client.DeviceSummary());
    }

    [Fact]
    public void An_Android_Phone_Without_Hints_Has_No_Made_Up_Model()
    {
        var client = Reader.ReadDevice(ChromeAndroid);

        Assert.Equal(DeviceTypes.Mobile, client.DeviceType);
        Assert.Equal("", client.DeviceModel);
        Assert.Equal("Android 10", client.Os);
    }

    [Theory]
    [InlineData(SafariIphone, DeviceTypes.Mobile, "iPhone", "iOS 18.1")]
    [InlineData(SafariIpad, DeviceTypes.Tablet, "iPad", "iOS 17.4")]
    [InlineData(ChromeAndroidTablet, DeviceTypes.Tablet, "", "Android 10")]
    [InlineData(FirefoxMac, DeviceTypes.Desktop, "Mac", "macOS 10.15")]
    public void Phones_Tablets_And_Computers_Are_Told_Apart(string userAgent, string deviceType, string model, string os)
    {
        var client = Reader.ReadDevice(userAgent);

        Assert.Equal(deviceType, client.DeviceType);
        Assert.Equal(model, client.DeviceModel);
        Assert.Equal(os, client.Os);
    }

    [Theory]
    [InlineData("curl/8.4.0")]
    [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)")]
    [InlineData("WhatsApp/2.23.20.0")]
    public void A_Program_Is_A_Bot(string userAgent)
    {
        var client = Reader.ReadDevice(userAgent);

        Assert.True(client.IsAutomated);
        Assert.Equal(DeviceTypes.Bot, client.DeviceType);
    }

    [Fact]
    public void No_User_Agent_Is_An_Unknown_Automated_Client()
    {
        var client = Reader.ReadDevice("");

        Assert.True(client.IsAutomated);
        Assert.Equal(DeviceTypes.Unknown, client.DeviceType);
        Assert.Equal("Unknown device", client.DeviceSummary());
    }

    [Fact]
    public void A_Hint_With_Markup_Is_Ignored()
    {
        var client = Reader.ReadDevice(ChromeAndroid, Hints(("Sec-CH-UA-Model", "\"<script>alert(1)</script>\"")));

        Assert.Equal("", client.DeviceModel);
    }

    [Fact]
    public void A_Very_Long_User_Agent_Is_Cut_Before_It_Is_Read()
    {
        var client = Reader.ReadDevice(ChromeWindows + new string('x', 20_000));

        Assert.Equal(500, client.UserAgent.Length);
        Assert.Equal("Chrome", client.Browser);
    }

    [Theory]
    [InlineData("Kuwait City", "Al Asimah", "Kuwait", "Kuwait City, Al Asimah, Kuwait")]
    [InlineData("", "", "Kuwait", "Kuwait")]
    [InlineData("Singapore", "Singapore", "Singapore", "Singapore")]
    [InlineData("", "", "", "")]
    public void A_Place_Leaves_Out_Unknown_And_Repeated_Parts(string city, string region, string country, string expected)
    {
        Assert.Equal(expected, ClientDetails.Place(city, region, country));
    }
}
