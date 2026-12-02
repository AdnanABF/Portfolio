using System.Text.RegularExpressions;
using UAParser;

namespace Portfolio.API.Infrastructure.Visitors;

/// <summary>The kinds of device a visitor can be on, as stored in the visit and CV download tables.</summary>
public static class DeviceTypes
{
    public const string Desktop = "Desktop";
    public const string Mobile = "Mobile";
    public const string Tablet = "Tablet";
    public const string Bot = "Bot";
    public const string Unknown = "Unknown";
}

/// <summary>What a request says about its device and browser, and where its address is.</summary>
public sealed record ClientDetails
{
    public string IpAddress { get; init; } = "";
    public string UserAgent { get; init; } = "";
    public bool IsAutomated { get; init; }
    public string Browser { get; init; } = "";
    public string BrowserVersion { get; init; } = "";
    public string Os { get; init; } = "";
    public string DeviceType { get; init; } = DeviceTypes.Unknown;
    public string DeviceModel { get; init; } = "";
    public IpLocation Location { get; init; } = IpLocation.Unknown;

    /// <summary>One line for logs and the activity list, for example "Chrome 131 on Android 14 (Pixel 8)".</summary>
    public string DeviceSummary()
    {
        if (string.IsNullOrWhiteSpace(UserAgent)) return "Unknown device";
        var browser = string.Join(' ', new[] { Browser, BrowserVersion }.Where(s => !string.IsNullOrEmpty(s)));
        var text = string.IsNullOrEmpty(Os) ? browser : $"{browser} on {Os}";
        return string.IsNullOrEmpty(DeviceModel) ? text : $"{text} ({DeviceModel})";
    }

    /// <summary>"City, Region, Country", leaving out the parts that are unknown or repeated.</summary>
    public static string Place(string? city, string? region, string? country)
    {
        var parts = new List<string>();
        foreach (var part in new[] { city, region, country })
        {
            if (!string.IsNullOrWhiteSpace(part) && !parts.Contains(part)) parts.Add(part);
        }
        return string.Join(", ", parts);
    }
}

public interface IClientDetailsReader
{
    /// <summary>Device, browser and location of the request's sender.</summary>
    ClientDetails Read(HttpContext httpContext);

    /// <summary>Device and browser only (no location lookup), from the User-Agent and the browser's hints.</summary>
    ClientDetails ReadDevice(string? userAgent, IHeaderDictionary? headers = null);
}

/// <summary>
/// Reads the browser, system and device from the User-Agent, improved by the client hints Chrome and Edge send when
/// the website asks for them (Accept-CH): the phone model and the real system version, which the User-Agent hides.
/// Firefox and Safari send no hints, so for them the User-Agent is all there is.
/// </summary>
public sealed partial class ClientDetailsReader : IClientDetailsReader
{
    // Building the parser compiles a large set of patterns, so it is done once.
    private static readonly Lazy<Parser> UaParser = new(() => Parser.GetDefault());

    // UAParser's names for "no real device name in the User-Agent".
    private static readonly HashSet<string> NoModel = new(StringComparer.OrdinalIgnoreCase)
    {
        "Other", "K", "Generic Smartphone", "Generic Tablet", "Generic Feature Phone", "Spider", "Generic Desktop"
    };

    /// <summary>The longest User-Agent kept; anything after it is dropped before it is read or stored.</summary>
    public const int MaxUserAgentLength = 500;

    private readonly IIpLocationLookup _locations;

    public ClientDetailsReader(IIpLocationLookup locations)
    {
        _locations = locations;
    }

    public ClientDetails Read(HttpContext httpContext)
    {
        var ip = Extensions.HttpContextExtensions.GetClientIpAddress(httpContext);
        var device = ReadDevice(httpContext.Request.Headers.UserAgent.ToString(), httpContext.Request.Headers);
        return device with { IpAddress = ip, Location = _locations.Lookup(ip) };
    }

    public ClientDetails ReadDevice(string? userAgent, IHeaderDictionary? headers = null)
    {
        // Cut before reading, so a huge User-Agent costs no more to parse than a normal one. 500 is the stored length.
        var ua = (userAgent ?? "").Trim();
        if (ua.Length > MaxUserAgentLength) ua = ua[..MaxUserAgentLength];
        if (ua.Length == 0) return new ClientDetails { IsAutomated = true, DeviceType = DeviceTypes.Unknown };

        var automated = ClientClassifier.IsAutomated(ua);
        string browser = "", version = "", os = "", model = "";
        try
        {
            var info = UaParser.Value.Parse(ua);
            browser = BrowserName(info.UA.Family);
            version = info.UA.Major ?? "";
            os = FormatOs(info.OS.Family, info.OS.Major, info.OS.Minor);
            if (!NoModel.Contains(info.Device.Family ?? "")) model = info.Device.Family ?? "";
        }
        catch
        {
            // An odd User-Agent only means fewer details.
        }

        var hintModel = Hint(headers, "Sec-CH-UA-Model");
        if (!string.IsNullOrEmpty(hintModel)) model = hintModel;
        os = OsFromHints(Hint(headers, "Sec-CH-UA-Platform"), Hint(headers, "Sec-CH-UA-Platform-Version")) ?? os;

        return new ClientDetails
        {
            UserAgent = ua,
            IsAutomated = automated,
            Browser = Cut(browser, 50),
            BrowserVersion = Cut(version, 20),
            Os = Cut(os, 50),
            DeviceType = automated ? DeviceTypes.Bot : DeviceTypeOf(ua, Hint(headers, "Sec-CH-UA-Mobile")),
            DeviceModel = Cut(model, 100)
        };
    }

    /// <summary>
    /// The browser's family name. UAParser names phone builds separately ("Chrome Mobile", "Mobile Safari"), but the
    /// device type already says it is a phone, and one name per browser keeps the visit counts together.
    /// </summary>
    private static string BrowserName(string? family) => family switch
    {
        null or "" or "Other" => "",
        "Mobile Safari" or "Mobile Safari UI/WKWebView" => "Safari",
        "Chrome Mobile" or "Chrome Mobile iOS" => "Chrome",
        "Chrome Mobile WebView" => "Chrome WebView",
        "Firefox Mobile" or "Firefox iOS" => "Firefox",
        "Edge Mobile" => "Edge",
        _ => family
    };

    private static string DeviceTypeOf(string ua, string? mobileHint)
    {
        if (ua.Contains("iPad", StringComparison.OrdinalIgnoreCase) || ua.Contains("Tablet", StringComparison.OrdinalIgnoreCase)) return DeviceTypes.Tablet;
        // Android phones say "Mobile"; Android tablets leave it out.
        if (ua.Contains("Android", StringComparison.OrdinalIgnoreCase) && !ua.Contains("Mobile", StringComparison.OrdinalIgnoreCase)) return DeviceTypes.Tablet;
        if (mobileHint == "?1" || ua.Contains("Mobi", StringComparison.OrdinalIgnoreCase) || ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase)) return DeviceTypes.Mobile;
        return DeviceTypes.Desktop;
    }

    private static string FormatOs(string? family, string? major, string? minor)
    {
        if (string.IsNullOrEmpty(family) || family == "Other") return "";
        if (family == "Mac OS X") family = "macOS";
        if (string.IsNullOrEmpty(major)) return family;
        // Apple versions need the minor number (iOS 17.4); for Windows and Android the major one is the version.
        var appleish = family is "macOS" or "iOS";
        return appleish && !string.IsNullOrEmpty(minor) ? $"{family} {major}.{minor}" : $"{family} {major}";
    }

    /// <summary>
    /// The real system version from the hints. Every Windows 10 and 11 browser says "Windows NT 10.0", and Chrome on
    /// Android says "Android 10" whatever the version; the hint has the truth (Windows 11 reports 13 or higher).
    /// </summary>
    private static string? OsFromHints(string? platform, string? platformVersion)
    {
        if (string.IsNullOrEmpty(platform) || string.IsNullOrEmpty(platformVersion)) return null;
        var parts = platformVersion.Split('.');
        if (!int.TryParse(parts[0], out var major)) return null;

        return platform switch
        {
            "Windows" => major >= 13 ? "Windows 11" : major > 0 ? "Windows 10" : "Windows",
            "Android" => $"Android {major}",
            "macOS" => parts.Length > 1 && parts[1] != "0" ? $"macOS {major}.{parts[1]}" : $"macOS {major}",
            "Chrome OS" or "Chromium OS" => "ChromeOS",
            _ => major > 0 ? $"{platform} {major}" : platform
        };
    }

    /// <summary>A client hint without its quotes ("Pixel 8" comes as "\"Pixel 8\""), cut to a safe length.</summary>
    private static string? Hint(IHeaderDictionary? headers, string name)
    {
        if (headers == null || !headers.TryGetValue(name, out var values)) return null;
        var value = values.ToString().Trim().Trim('"').Trim();
        if (value.Length == 0) return null;
        return SafeHint().IsMatch(value) ? Cut(value, 100) : null;
    }

    // Hints are sent by the visitor, so only plain text is kept.
    [GeneratedRegex(@"^[\w .,()+?/-]+$")]
    private static partial Regex SafeHint();

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>Tells programs (crawlers, link previews, scripts) apart from browsers by what their User-Agent says.</summary>
public static partial class ClientClassifier
{
    // Crawlers and link previews (they fetch a link when it is shared in a chat), plus the common HTTP tools and
    // libraries scripts use. Real browsers never say any of these words in their User-Agent.
    [GeneratedRegex(
        "bot|crawl|spider|slurp|preview|facebookexternalhit|embedly|headless|lighthouse|pingdom|uptime|monitor|" +
        "whatsapp|telegram|slack|discord|skype|curl|wget|python|httpclient|http-client|okhttp|java/|go-http|axios|" +
        "node-fetch|undici|libwww|scrapy|postman|insomnia|httpie|aiohttp|php|ruby|perl|powershell|winhttp",
        RegexOptions.IgnoreCase)]
    private static partial Regex AutomatedClient();

    /// <summary>True for an empty User-Agent or one that names a bot, crawler, link preview or script.</summary>
    public static bool IsAutomated(string? userAgent) =>
        string.IsNullOrWhiteSpace(userAgent) || AutomatedClient().IsMatch(userAgent);
}
