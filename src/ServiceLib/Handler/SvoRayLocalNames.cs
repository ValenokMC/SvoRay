namespace ServiceLib.Handler;

/// <summary>
/// Names that only the local network can answer (<c>router.lan</c>, <c>nas.home.arpa</c>, a bare
/// <c>printer</c>), and the DNS servers of the network SvoRay runs on.
/// </summary>
/// <remarks>
/// The core's public DNS has no such names, and the kill switch cuts the program's own DNS to the
/// router, so without a rule of their own they would never resolve. The rule sends them to the
/// router's DNS from the core, which the kill switch trusts. SvoRay sets the addresses on connect
/// (<c>SvoRayService.PrepareAsync</c>) from the adapter that carries the traffic.
/// </remarks>
public static class SvoRayLocalNames
{
    /// <summary>Suffixes of names that belong to the local network.</summary>
    public static readonly string[] Suffixes = ["lan", "home.arpa", "local", "internal", "localdomain"];

    /// <summary>The tag of the local names' DNS server in a sing-box config.</summary>
    public const string DnsTag = "local-names-dns";

    /// <summary>A domain with no dot in it: a name from the local search list or DHCP.</summary>
    public const string SingleLabelRegex = "^[^.]+$";

    /// <summary>The router's address: where local names go. Null while unknown.</summary>
    public static IPAddress? Gateway { get; set; }

    /// <summary>The DNS servers the network handed out (IPv4), most useful first.</summary>
    public static IReadOnlyList<IPAddress> NetworkDns { get; set; } = [];

    /// <summary>The server for local names: the gateway, else the network's first DNS.</summary>
    public static IPAddress? LocalNamesServer => Gateway ?? NetworkDns.FirstOrDefault();

    /// <summary>Sets the network's addresses; for tests and for the connect step.</summary>
    public static void Set(IPAddress? gateway, IEnumerable<IPAddress> dns)
    {
        Gateway = gateway;
        NetworkDns = dns.ToList();
    }

    /// <summary>
    /// The direct DNS list: public resolvers over HTTPS by address first, then the network's own
    /// servers, so a network that blocks third-party DNS (or a resolver that is blocked or lies)
    /// still answers for the direct domains.
    /// </summary>
    public static string DirectDnsList()
    {
        var list = new List<string>(SvoRayDnsResolver.DohServers);
        list.AddRange(NetworkDns.Select(item => item.ToString()));
        return string.Join(",", list.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The exceptions of the Windows system proxy for local names, added to the user's list when
    /// the proxy is set (wildcards in the WinINET form).
    /// </summary>
    public static string Merge(string exceptions)
    {
        var items = exceptions
            .Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        foreach (var suffix in Suffixes)
        {
            var pattern = $"*.{suffix}";
            if (!items.Contains(pattern, StringComparer.OrdinalIgnoreCase))
            {
                items.Add(pattern);
            }
        }
        return string.Join(";", items);
    }

    /// <summary>
    /// The adapter's usable DNS servers: IPv4, not loopback or link-local, at most two.
    /// </summary>
    public static List<IPAddress> UsableDns(IEnumerable<IPAddress> addresses)
    {
        return addresses
            .Where(item => item.AddressFamily == AddressFamily.InterNetwork
                && !IPAddress.IsLoopback(item)
                && !item.Equals(IPAddress.Any)
                && !item.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            .Distinct()
            .Take(2)
            .ToList();
    }
}
