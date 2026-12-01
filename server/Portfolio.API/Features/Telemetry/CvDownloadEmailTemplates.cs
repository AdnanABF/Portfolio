using System.Net;
using System.Text;
using Portfolio.API.Core.Entities;
using Portfolio.API.Features.Contact;
using Portfolio.API.Infrastructure.Visitors;

namespace Portfolio.API.Features.Telemetry;

/// <summary>
/// The owner's "someone downloaded your CV" email. Everything about the visitor comes from their request, so it is
/// HTML-encoded, and the free-text parts (User-Agent, referrer) are kept to one line.
/// </summary>
public static class CvDownloadEmailTemplates
{
    public static EmailContent OwnerAlert(CvDownload download, string fileName, int sentToday, int dailyLimit)
    {
        var source = download.Source switch
        {
            "home" => "Home page button",
            "command-palette" => "Quick menu (Ctrl+K)",
            _ => "Opened directly"
        };

        var place = ClientDetails.Place(download.City, download.Region, CountryNames.For(download.CountryCode));
        var device = string.Join(" · ", new[] { download.DeviceType, download.DeviceModel }.Where(s => !string.IsNullOrEmpty(s)));
        var browser = string.Join(' ', new[] { download.Browser, download.BrowserVersion }.Where(s => !string.IsNullOrEmpty(s)));

        var rows = new (string Label, string Value)[]
        {
            ("Time (UTC)", download.Timestamp.ToString("yyyy-MM-dd HH:mm")),
            ("Location", string.IsNullOrEmpty(place) ? "Unknown" : place),
            ("IP address", download.IpAddress),
            ("From", source),
            ("Referrer", ContactEmailTemplates.SingleLine(download.Referrer, 200)),
            ("Device", string.IsNullOrEmpty(device) ? "Unknown" : device),
            ("Browser", string.IsNullOrEmpty(browser) ? "Unknown" : browser),
            ("System", string.IsNullOrEmpty(download.Os) ? "Unknown" : download.Os),
            ("User-Agent", ContactEmailTemplates.SingleLine(download.UserAgent, 300)),
            ("File", ContactEmailTemplates.SingleLine(fileName, 200))
        };

        var footer = sentToday >= dailyLimit
            ? $"This is the last CV alert today ({dailyLimit} a day). Later downloads are still listed in the activity log."
            : "Every download, bots included, is listed in the activity log.";

        var text = new StringBuilder("Someone downloaded your CV. It looks like a person, not a bot.\n\n");
        foreach (var (label, value) in rows) text.Append(label).Append(": ").Append(value).Append('\n');
        text.Append('\n').Append(footer);

        var html = new StringBuilder("<!doctype html><html><body style=\"font-family:Arial,Helvetica,sans-serif;color:#222;line-height:1.5\">")
            .Append("<div style=\"max-width:560px\"><p>Someone downloaded your CV. It looks like a person, not a bot.</p>")
            .Append("<table style=\"border-collapse:collapse;font-size:14px\">");
        foreach (var (label, value) in rows)
        {
            html.Append("<tr><td style=\"padding:4px 12px 4px 0;color:#666;vertical-align:top\">").Append(label)
                .Append("</td><td style=\"padding:4px 0\">").Append(WebUtility.HtmlEncode(value)).Append("</td></tr>");
        }
        html.Append("</table><p style=\"color:#666;font-size:13px\">").Append(WebUtility.HtmlEncode(footer)).Append("</p></div></body></html>");

        return new EmailContent("Your CV was downloaded", html.ToString(), text.ToString());
    }
}
