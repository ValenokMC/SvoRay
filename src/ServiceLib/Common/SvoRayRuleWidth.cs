namespace ServiceLib.Common;

/// <summary>
/// Whether a "direct" matcher from a subscription is too wide to honour. A server may send
/// Russian sites or its own network direct, but not a rule that takes the whole internet, or a
/// whole top-level zone, out of the tunnel while the app shows everything going through the VPN.
/// </summary>
public static class SvoRayRuleWidth
{
    /// <summary>Shortest IPv4 prefix a direct rule may name; /8 is a single allocation.</summary>
    public const int MinIPv4Prefix = 8;

    /// <summary>Shortest IPv6 prefix a direct rule may name.</summary>
    public const int MinIPv6Prefix = 16;

    /// <summary>
    /// A substring, keyword or regexp that matches this many of <see cref="Probes"/> is not about
    /// one service but about everything, or a whole zone such as <c>.ru</c>.
    /// </summary>
    private const int MaxProbeHits = 3;

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>Unrelated well-known names in several zones.</summary>
    private static readonly string[] Probes =
    [
        "google.com", "youtube.com", "wikipedia.org", "github.com", "telegram.org", "microsoft.com",
        "example.net", "bbc.co.uk", "spiegel.de", "yandex.ru", "vk.com", "mail.ru", "ozon.ru",
        "gosuslugi.ru", "wildberries.ru", "xn--80aswg.xn--p1ai", "xn--d1acj3b.xn--p1ai",
    ];

    /// <summary>
    /// True for an IP matcher that covers too much: <c>0.0.0.0/0</c>, <c>::/0</c>, prefixes
    /// shorter than /8 (IPv4) or /16 (IPv6), the IPv4-mapped equivalents, and negated geoip lists.
    /// </summary>
    public static bool IsTooWideIp(string entry)
    {
        var text = entry.Trim();
        if (text.StartsWith(Global.GeoIPPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return text.Length == Global.GeoIPPrefix.Length || text[Global.GeoIPPrefix.Length] == '!';
        }

        var slash = text.IndexOf('/');
        if (slash < 0)
        {
            return false;
        }
        if (!IPAddress.TryParse(text[..slash], out var address) || !int.TryParse(text[(slash + 1)..], out var prefix))
        {
            // Not a prefix the cores understand either; a direct rule gets no benefit of the doubt.
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return prefix < MinIPv4Prefix;
        }
        if (address.IsIPv4MappedToIPv6)
        {
            return prefix - 96 < MinIPv4Prefix;
        }
        return prefix < MinIPv6Prefix;
    }

    /// <summary>
    /// True for a domain matcher in Xray syntax that covers too much: a top-level zone
    /// (<c>domain:ru</c>, <c>.ru</c>), an empty one, or a substring, keyword or regexp that
    /// matches names across services (<c>regexp:.</c>, <c>keyword:com</c>, <c>regexp:\.ru$</c>).
    /// Geosite lists are curated and stay.
    /// </summary>
    public static bool IsTooWideDomain(string entry)
    {
        var text = entry.Trim();
        if (text.StartsWith(Global.GeoSitePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return text.Length == Global.GeoSitePrefix.Length;
        }
        if (TryStrip(text, "full:", out var full))
        {
            return full.Length == 0;
        }
        if (TryStrip(text, "domain:", out var domain))
        {
            return IsZone(domain);
        }
        if (TryStrip(text, "regexp:", out var pattern))
        {
            return MatchesTooMany(pattern, regex: true);
        }
        if (TryStrip(text, "keyword:", out var keyword))
        {
            return MatchesTooMany(keyword, regex: false);
        }

        // A plain entry is a substring match in Xray.
        return text.StartsWith('.') && IsZone(text) || MatchesTooMany(text, regex: false);
    }

    private static bool TryStrip(string text, string prefix, out string rest)
    {
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            rest = text[prefix.Length..];
            return true;
        }
        rest = string.Empty;
        return false;
    }

    /// <summary>A bare label such as <c>ru</c> or <c>.com</c>: the whole zone under it.</summary>
    private static bool IsZone(string suffix) => !suffix.Trim('.').Contains('.');

    private static bool MatchesTooMany(string pattern, bool regex)
    {
        if (pattern.Length == 0)
        {
            return true;
        }
        if (!regex)
        {
            return Probes.Count(p => p.Contains(pattern, StringComparison.OrdinalIgnoreCase)) >= MaxProbeHits;
        }

        try
        {
            var expression = new Regex(pattern, RegexOptions.CultureInvariant, RegexTimeout);
            return Probes.Count(expression.IsMatch) >= MaxProbeHits;
        }
        catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
        {
            // Unreadable or too slow to judge: not honoured for a direct rule.
            return true;
        }
    }
}
