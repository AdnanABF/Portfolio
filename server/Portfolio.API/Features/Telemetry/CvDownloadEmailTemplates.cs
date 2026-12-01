using System.Net;
using System.Text;
using Portfolio.API.Core.Entities;
using Portfolio.API.Features.Contact;

namespace Portfolio.API.Features.Telemetry;

/// <summary>
/// The owner's "someone downloaded your CV" email. The User-Agent and referrer come from the visitor's request, so they
/// are HTML-encoded and kept to one line.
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

        var rows = new (string Label, string Value)[]
        {
            ("Time (UTC)", download.Timestamp.ToString("yyyy-MM-dd HH:mm")),
            ("Country", download.CountryCode),
            ("From", source),
            ("Referrer", ContactEmailTemplates.SingleLine(download.Referrer, 200)),
            ("Browser", ContactEmailTemplates.SingleLine(download.UserAgent, 300)),
            ("IP address", download.IpAddress),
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
