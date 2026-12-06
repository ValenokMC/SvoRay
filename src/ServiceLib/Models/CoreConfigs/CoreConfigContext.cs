namespace ServiceLib.Models.CoreConfigs;

public record CoreConfigContext
{
    public required ProfileItem Node { get; init; }
    public required ECoreType RunCoreType { get; init; }
    public RoutingItem? RoutingItem { get; init; }
    public DNSItem? RawDnsItem { get; init; }
    public SimpleDNSItem SimpleDnsItem { get; init; } = new();
    public Dictionary<string, ProfileItem> AllProxiesMap { get; init; } = new();
    public Config AppConfig { get; init; } = new();
    public FullConfigTemplateItem? FullConfigTemplate { get; init; } = new();

    public Dictionary<string, string> CustomOutboundContent { get; init; } = new();

    // Test ServerTestItem Map
    public Dictionary<string, string> ServerTestItemMap { get; init; } = new();

    // TUN Compatibility
    public bool IsTunEnabled { get; init; } = false;
    public HashSet<string> ProtectDomainList { get; init; } = [];
    // Typically, it is the core of the outbound chain
    public HashSet<ECoreType> ProtectCoreTypeList { get; init; } = [];

    /// <summary>
    /// Servers the core is generated with besides <see cref="Node"/>, behind a manual selector,
    /// so a later switch between them needs no restart. Null for the usual single server.
    /// See <see cref="ServerSwitchCandidates"/>.
    /// </summary>
    public List<ProfileItem>? SwitchCandidates { get; init; }

    /// <summary>
    /// The subscription chooses its fastest server by itself: the core is generated with standbys
    /// among <see cref="SwitchCandidates"/> and fails over to one on its own. See <see cref="SvoRayAutoFailover"/>.
    /// </summary>
    public bool AutoFailover { get; init; }

    /// <summary>The connection is metered when the config is generated: the failover probes less often.</summary>
    public bool IsMetered { get; init; }

    /// <summary>
    /// Routing matchers (<c>domain:host</c>) for the hosts the subscriptions are downloaded from.
    /// A rule sending them through the proxy comes before every other routing rule, so a refresh
    /// reaches a blocked provider through the VPN whatever a "direct" list says. See
    /// <see cref="SvoRaySubscriptionFetch.HostMatchers"/>.
    /// </summary>
    public List<string> SubscriptionProxyHosts { get; init; } = [];

    public bool IsWindows { get; init; }
    public bool IsMacOS { get; init; }
    public bool IsLinux { get; init; }

    // Defaults to true so that a context built without this flag keeps routing IPv6 into the
    // tunnel; only a positive detection of the host having no global IPv6 address turns it off.
    public bool HasGlobalIPv6Address { get; init; } = true;

    /// <summary>The server in use is known to have no IPv4 address. See <see cref="SvoRayTunIPv6"/>.</summary>
    public bool IsServerIPv6Only { get; init; }

    /// <summary>Windows marks a network the computer is on "Public": LAN access stays closed. See <see cref="SvoRayLanAccess"/>.</summary>
    public bool IsPublicNetwork { get; init; }

    /// <summary>This computer's own addresses, which the LAN port must not reach. Read only when LAN access is on.</summary>
    public List<string> HostAddresses { get; init; } = [];

    // Generation Context
    public Dictionary<object, string> CustomOutboundMap { get; init; } = new();
}
