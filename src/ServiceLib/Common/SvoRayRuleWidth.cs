namespace ServiceLib.Common;

/// <summary>
/// Whether a "direct" matcher from a subscription is too wide to honour. A server may send
/// Russian sites or its own network direct, but not a rule that takes the whole internet out of
/// the tunnel while the app shows everything going through the VPN. Rules from a full JSON config
/// are judged strictly (a whole top-level zone is refused too); the Happ routing profile keeps
/// working as in Happ and INCY, zones included.
/// </summary>
public static class SvoRayRuleWidth
{
    /// <summary>Where a direct matcher came from; decides how strictly it is judged.</summary>
    public enum RuleSource
    {
        /// <summary>A rule taken from a full JSON config: whole zones and short prefixes are refused.</summary>
        JsonConfig,

        /// <summary>
        /// The Happ routing profile (<c>routing</c> header, <c>happ://routing</c> links). Honoured as
        /// Happ and INCY do, including top-level zones such as <c>domain:ru</c>; only matchers that
        /// take the whole internet out of the tunnel are refused.
        /// </summary>
        HappProfile,
    }

    /// <summary>Shortest IPv4 prefix a direct rule may name; /8 is a single allocation.</summary>
    public const int MinIPv4Prefix = 8;

    /// <summary>Shortest IPv6 prefix a direct rule may name.</summary>
    public const int MinIPv6Prefix = 16;

    /// <summary>
    /// A substring, keyword or regexp that matches this many of <see cref="Probes"/> is not about
    /// one service but about everything, or a whole zone such as <c>.ru</c>.
    /// </summary>
    private const int MaxProbeHits = 3;

    /// <summary>
    /// For a Happ profile a zone-sized pattern (<c>keyword:ru</c>, <c>regexp:\.ru$</c>) is fine;
    /// only one that matches nearly every probe, across zones, is refused.
    /// </summary>
    private const int MaxHappProbeHits = 14;

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>Unrelated well-known names in several zones.</summary>
    private static readonly string[] Probes =
    [
        "google.com", "youtube.com", "wikipedia.org", "github.com", "telegram.org", "microsoft.com",
        "example.net", "bbc.co.uk", "spiegel.de", "yandex.ru", "vk.com", "mail.ru", "ozon.ru",
        "gosuslugi.ru", "wildberries.ru", "xn--80aswg.xn--p1ai", "xn--d1acj3b.xn--p1ai",
    ];

    /// <summary>
    /// Local special-purpose ranges (multicast, reserved, broadcast, link-local, unique local).
    /// They never reach the internet, so sending them direct is what LAN discovery needs and
    /// their short prefixes are not "too wide".
    /// </summary>
    private static readonly (IPAddress Network, int Bits)[] LocalRanges =
    [
        (IPAddress.Parse("224.0.0.0"), 4),
        (IPAddress.Parse("240.0.0.0"), 4),
        (IPAddress.Parse("255.255.255.255"), 32),
        (IPAddress.Parse("169.254.0.0"), 16),
        (IPAddress.Parse("fe80::"), 10),
        (IPAddress.Parse("fc00::"), 7),
        (IPAddress.Parse("ff00::"), 8),
    ];

    /// <summary>
    /// True for an IP matcher that covers too much: <c>0.0.0.0/0</c>, <c>::/0</c>, prefixes
    /// shorter than /8 (IPv4) or /16 (IPv6), the IPv4-mapped equivalents, negated and bare geoip
    /// entries, and prefixes that cannot be read. Local special-purpose ranges are never too wide.
    /// The limits are the same for both sources.
    /// </summary>
    public static bool IsTooWideIp(string entry, RuleSource source = RuleSource.JsonConfig)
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

        if (IsLocalRange(address, prefix))
        {
            return false;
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

    /// <summary>True when the prefix lies inside one of the local special-purpose ranges.</summary>
    private static bool IsLocalRange(IPAddress address, int prefix)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
            prefix -= 96;
        }
        var bytes = address.GetAddressBytes();
        if (prefix < 0 || prefix > bytes.Length * 8)
        {
            return false;
        }

        foreach (var (network, bits) in LocalRanges)
        {
            var baseBytes = network.GetAddressBytes();
            if (baseBytes.Length != bytes.Length || prefix < bits)
            {
                continue;
            }
            var same = true;
            for (var i = 0; i < bits && same; i++)
            {
                same = ((bytes[i / 8] ^ baseBytes[i / 8]) & (0x80 >> (i % 8))) == 0;
            }
            if (same)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// True for a domain matcher in Xray syntax that covers too much. From a JSON config: a
    /// top-level zone (<c>domain:ru</c>, <c>.ru</c>), an empty one, or a substring, keyword or
    /// regexp that matches names across services (<c>regexp:.</c>, <c>keyword:com</c>,
    /// <c>regexp:\.ru$</c>). From a Happ profile: only an empty matcher or one that matches
    /// nearly every name (<c>regexp:.</c>, <c>keyword:.</c>); zones stay. Geosite lists are
    /// curated and stay.
    /// </summary>
    public static bool IsTooWideDomain(string entry, RuleSource source = RuleSource.JsonConfig)
    {
        var text = entry.Trim();
        var happ = source == RuleSource.HappProfile;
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
            return domain.Trim('.').Length == 0 || !happ && IsZone(domain);
        }
        if (TryStrip(text, "regexp:", out var pattern))
        {
            return MatchesTooMany(pattern, regex: true, happ);
        }
        if (TryStrip(text, "keyword:", out var keyword))
        {
            return MatchesTooMany(keyword, regex: false, happ);
        }

        // A plain entry is a substring match in Xray.
        return !happ && text.StartsWith('.') && IsZone(text) || MatchesTooMany(text, regex: false, happ);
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

    private static bool MatchesTooMany(string pattern, bool regex, bool happ)
    {
        if (pattern.Length == 0)
        {
            return true;
        }
        var limit = happ ? MaxHappProbeHits : MaxProbeHits;
        if (!regex)
        {
            return Probes.Count(p => p.Contains(pattern, StringComparison.OrdinalIgnoreCase)) >= limit;
        }

        try
        {
            var expression = new Regex(pattern, RegexOptions.CultureInvariant, RegexTimeout);
            return Probes.Count(expression.IsMatch) >= limit;
        }
        catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
        {
            // Unreadable or too slow to judge: not honoured for a direct rule.
            return true;
        }
    }
}
