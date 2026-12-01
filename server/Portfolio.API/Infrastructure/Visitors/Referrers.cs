namespace Portfolio.API.Infrastructure.Visitors;

/// <summary>
/// Makes a referrer safe to store. A page address can carry private values in its query (a password reset or invite
/// link has a one-time token), so only the scheme, host and path are kept.
/// </summary>
public static class Referrers
{
    /// <summary>"https://host/path" from a web address, or "" when the value is not an http or https address.</summary>
    public static string Clean(string? value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)) return "";
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return "";

        // Authority leaves out any "user:password@" part; AbsolutePath leaves out the query and fragment.
        var cleaned = $"{uri.Scheme}://{uri.Authority}{uri.AbsolutePath}";
        return cleaned.Length <= 255 ? cleaned : cleaned[..255];
    }

    /// <summary>Whether a cleaned referrer is on one of the given sites ("www." and case are ignored).</summary>
    public static bool IsOnSite(string cleanedReferrer, IEnumerable<string?> siteAddresses)
    {
        if (!Uri.TryCreate(cleanedReferrer, UriKind.Absolute, out var referrer)) return false;
        var host = BareHost(referrer.Host);
        foreach (var site in siteAddresses)
        {
            if (Uri.TryCreate(site, UriKind.Absolute, out var siteUri) && BareHost(siteUri.Host) == host) return true;
        }
        return false;
    }

    private static string BareHost(string host)
    {
        host = host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }
}
