namespace ServiceLib.Common;

/// <summary>
/// The choices the Network and Bypass pages offer, and the checks they run before a save. The
/// lists are v2rayN's (Global), with the presets that only make sense in China taken out: the
/// Chinese public resolvers (DNSPod, AliDNS) and the "geoip:cn" check. A value the user typed
/// stays as it is; only what the pages suggest changes.
/// </summary>
public static class SvoRayNetworkOptions
{
    /// <summary>Parts of a preset that mark it as one of the Chinese public resolvers.</summary>
    private static readonly string[] ChineseResolverMarks =
    [
        "119.29.29.29",
        "223.5.5.5",
        "doh.pub",
        "alidns.com",
    ];

    private const string ChinaGeoIp = "geoip:cn";

    /// <summary>Xray's domain strategies (resolve strategies of the DNS page and the Freedom outbound).</summary>
    public static IReadOnlyList<string> DomainStrategies => Global.DomainStrategy;

    /// <summary>sing-box's domain strategies for outbounds.</summary>
    public static IReadOnlyList<string> DomainStrategiesSingbox => Global.DomainStrategies4Sbox;

    /// <summary>The outbound DNS address of a custom DNS: IP-only resolvers, without the Chinese ones.</summary>
    public static IReadOnlyList<string> OutboundDnsAddresses { get; } = WithoutChineseResolvers(Global.DomainPureIPDNSAddress);

    /// <summary>What "Validate expected IPs" suggests, without the check for China.</summary>
    public static IReadOnlyList<string> ExpectedIPs { get; } =
        Global.ExpectedIPs.Where(item => !item.Equals(ChinaGeoIp, StringComparison.OrdinalIgnoreCase)).ToList();

    public static IReadOnlyList<string> FakeIPRanges => Global.FakeIPRanges;

    public static IReadOnlyList<string> SystemProxyProtocols => Global.IEProxyProtocols;

    public static IReadOnlyList<string> TunIcmpRoutingPolicies => Global.TunIcmpRoutingPolicies;

    public static IReadOnlyList<string> TunIPv4Addresses => Global.TunIPv4Address;

    public static IReadOnlyList<string> TunIPv6Addresses => Global.TunIPv6Address;

    public static IReadOnlyList<string> SniffingProtocols => Global.destOverrideProtocols;

    public static IReadOnlyList<string> Fingerprints => Global.Fingerprints;

    public static IReadOnlyList<string> UserAgents => Global.UserAgent;

    public static IReadOnlyList<string> FragmentPackets => Global.FragmentPacketsOptions;

    public static IReadOnlyList<string> SingboxMuxProtocols => Global.SingboxMuxs;

    public static IReadOnlyList<string> LogLevels => Global.LogLevels;

    /// <summary>What Xray's XUDP does with UDP 443 (QUIC); empty leaves it to Xray.</summary>
    public static IReadOnlyList<string> XudpProxyUDP443Policies { get; } = ["reject", "skip", ""];

    /// <summary>The presets without the Chinese public resolvers; nothing else is touched.</summary>
    public static List<string> WithoutChineseResolvers(IEnumerable<string> presets)
        => presets.Where(preset => !IsChineseResolver(preset)).ToList();

    /// <summary>Whether a preset names a Chinese public resolver, alone or in a list.</summary>
    public static bool IsChineseResolver(string? preset)
        => preset is not null
           && ChineseResolverMarks.Any(mark => preset.Contains(mark, StringComparison.OrdinalIgnoreCase));

    private static int _fragmentOnSingboxNoted;

    /// <summary>
    /// With sing-box the fragment switch only turns on its TLS fragmenting with sing-box's own
    /// fixed parameters: the packets, lengths, intervals and max split are Xray's. Logged once per
    /// run, the first time a sing-box config is built with fragment on.
    /// </summary>
    public static void NoteFragmentOnSingbox()
    {
        if (Interlocked.Exchange(ref _fragmentOnSingboxNoted, 1) == 0)
        {
            Logging.SaveLog("SvoRay: fragment is on with sing-box, which splits the TLS handshake with its own fixed settings; the packets, length, interval and max split settings apply to Xray only");
        }
    }

    /// <summary>
    /// The check v2rayN's settings window runs on the fragment parameters: each length and interval
    /// is a number or a range ("10-20"), the max split empty or a range from 0 to 10000.
    /// </summary>
    public static bool IsValidFragment(IEnumerable<string>? lengths, IEnumerable<string>? delays, string? maxSplit)
    {
        if ((lengths ?? []).Any(item => !Utils.TryParseRange(item, 0, int.MaxValue, out _, out _)))
        {
            return false;
        }
        if ((delays ?? []).Any(item => !Utils.TryParseRange(item, 0, int.MaxValue, out _, out _)))
        {
            return false;
        }
        return maxSplit.IsNullOrEmpty() || Utils.TryParseMaxSplit(maxSplit, 0, 10000, out _, out _);
    }

    /// <summary>The local port is a port number SvoRay can listen on.</summary>
    public static bool IsValidLocalPort(int port) => port > 0 && port < Global.MaxPort;

    /// <summary>A Mux limit: empty for Xray's default, or a positive number of connections.</summary>
    public static bool IsValidMuxConcurrency(int? value) => value is null or > 0;

    /// <summary>A Hysteria speed in Mbit/s: zero leaves it unset, a negative one makes no sense.</summary>
    public static bool IsValidBandwidth(int value) => value >= 0;

    /// <summary>
    /// The sniffing types with one switched on or off, in the order the page lists them; a type
    /// the page does not know (written by hand) stays. Returns a new list.
    /// </summary>
    public static List<string> WithSniffingProtocol(IEnumerable<string>? current, string protocol, bool on)
    {
        var set = new HashSet<string>(current ?? [], StringComparer.OrdinalIgnoreCase);
        if (on)
        {
            set.Add(protocol);
        }
        else
        {
            set.Remove(protocol);
        }
        var known = SniffingProtocols.Where(set.Contains).ToList();
        var unknown = (current ?? [])
            .Where(item => set.Contains(item) && !SniffingProtocols.Contains(item, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return [.. known, .. unknown];
    }
}
