namespace ServiceLib.Handler;

/// <summary>Where a kill switch filter applies: outgoing connects or accepted incoming ones, per IP version.</summary>
public enum KillSwitchLayer
{
    ConnectV4,
    ConnectV6,
    AcceptV4,
    AcceptV6,
}

/// <summary>
/// One condition of a kill switch filter. Conditions on different fields must all match;
/// a filter without conditions matches everything on its layer.
/// </summary>
public abstract record KillSwitchCondition
{
    /// <summary>Traffic that never leaves the PC (127.0.0.1, ::1, the local proxy port).</summary>
    public sealed record Loopback : KillSwitchCondition;

    /// <summary>Traffic of the program at <paramref name="Path"/>.</summary>
    public sealed record Application(string Path) : KillSwitchCondition;

    /// <summary>Traffic through the network adapter with that LUID.</summary>
    public sealed record Interface(ulong Luid) : KillSwitchCondition;

    public sealed record Protocol(byte Number) : KillSwitchCondition;

    public sealed record LocalPort(ushort Port) : KillSwitchCondition;

    public sealed record RemotePort(ushort Port) : KillSwitchCondition;

    public sealed record RemoteNetwork(IPAddress Address, byte PrefixLength) : KillSwitchCondition;
}

/// <summary>A port of the VPN server and the transport protocol it is reached over.</summary>
public readonly record struct KillSwitchPort(byte Protocol, ushort Port)
{
    public const byte Tcp = 6;
    public const byte Udp = 17;

    public override string ToString() => $"{(Protocol == Tcp ? "tcp" : Protocol == Udp ? "udp" : Protocol.ToString())}/{Port}";
}

public sealed record KillSwitchFilter(
    string Name,
    KillSwitchLayer Layer,
    bool Permit,
    byte Weight,
    IReadOnlyList<KillSwitchCondition> Conditions);

/// <summary>The firewall the kill switch writes its filters into.</summary>
public interface IKillSwitchFirewall : IDisposable
{
    /// <summary>
    /// Replaces the filters this firewall added before with <paramref name="filters"/>, all at
    /// once. On failure the previous filters stay in force.
    /// </summary>
    bool Apply(IReadOnlyList<KillSwitchFilter> filters);

    /// <summary>
    /// False only when the filters applied last are known to be gone: Windows dropped them, as it
    /// does with every dynamic filter when the firewall service (BFE) restarts. A check that
    /// cannot tell says true, so a passing error never takes the filters down to rebuild them.
    /// </summary>
    bool IsIntact() => true;
}

/// <summary>
/// Kill switch: while the user wants the VPN on, nothing reaches the internet except through it.
/// </summary>
/// <remarks>
/// Built on the Windows Filtering Platform, like the kill switches of WireGuard and Mullvad. A
/// block-all filter sits under a few exceptions: the tunnel adapter, the cores and SvoRay itself
/// (they carry the VPN and the "direct" routes: game mode, the domain list, the server's rules),
/// loopback (the local proxy port), the VPN server on its own and web ports, DHCP as client and as
/// Mobile Hotspot server, and the local network. DNS to the local network is not an exception - a
/// router forwards it to the provider, which would show every site the PC opens.
/// <para>
/// The filters live in a dynamic WFP session: Windows deletes them when SvoRay closes or crashes,
/// or when an update kills it. A kill switch that outlived its program would leave the PC without
/// internet and with nothing on screen to explain why, so this one never does.
/// </para>
/// </remarks>
public static class SvoRayKillSwitch
{
    private const string _tag = "SvoRay kill switch";

    public const byte PermitWeight = 15;
    public const byte DnsBlockWeight = 13;
    public const byte LanWeight = 12;
    public const byte BlockWeight = 0;

    private const byte Tcp = 6;
    private const byte Udp = 17;

    /// <summary>The adapters sing-box and Xray create for TUN on Windows.</summary>
    public static readonly string[] TunnelAdapterNames = ["singbox_tun", "xray_tun"];

    /// <summary>
    /// Private, shared (carrier-grade NAT, also used by Tailscale and ZeroTier), IETF protocol
    /// assignment (DS-Lite, 464XLAT) and link-local unicast ranges: the router's page, a NAS, a
    /// printer, a tailnet peer.
    /// </summary>
    public static readonly (IPAddress Address, byte Prefix)[] LocalUnicastV4 =
    [
        (IPAddress.Parse("10.0.0.0"), 8),
        (IPAddress.Parse("172.16.0.0"), 12),
        (IPAddress.Parse("192.168.0.0"), 16),
        (IPAddress.Parse("100.64.0.0"), 10),
        (IPAddress.Parse("192.0.0.0"), 24),
        (IPAddress.Parse("169.254.0.0"), 16),
    ];

    /// <summary>The local unicast ranges, multicast and the limited broadcast.</summary>
    public static readonly (IPAddress Address, byte Prefix)[] LocalNetworksV4 =
    [
        .. LocalUnicastV4,
        (IPAddress.Parse("224.0.0.0"), 4),
        (IPAddress.Parse("255.255.255.255"), 32),
    ];

    public static readonly (IPAddress Address, byte Prefix)[] LocalNetworksV6 =
    [
        (IPAddress.Parse("fe80::"), 10),
        (IPAddress.Parse("fc00::"), 7),
        (IPAddress.Parse("ff00::"), 8),
    ];

    /// <summary>
    /// Where DHCP talks over IPv4 apart from the answer to the PC's own request: the limited
    /// broadcast and the local unicast ranges (a lease is renewed with the server that gave it).
    /// </summary>
    public static readonly (IPAddress Address, byte Prefix)[] DhcpNetworksV4 =
    [
        (IPAddress.Broadcast, 32),
        .. LocalUnicastV4,
    ];

    /// <summary>DHCPv6 runs on the link: its answers and a hotspot's come from link-local addresses.</summary>
    public static readonly (IPAddress Address, byte Prefix)[] DhcpNetworksV6 =
    [
        (IPAddress.Parse("fe80::"), 10),
    ];

    /// <summary>All_DHCP_Relay_Agents_and_Servers, where a DHCPv6 client asks.</summary>
    private static readonly (IPAddress Address, byte Prefix) DhcpServersV6 = (IPAddress.Parse("ff02::1:2"), 128);

    /// <summary>
    /// Ports on the VPN server any program may use besides the server's own: some providers answer a
    /// blocked service's name with the server's address and serve the site there, over HTTP(S).
    /// </summary>
    public static readonly KillSwitchPort[] ServerWebPorts =
    [
        new(KillSwitchPort.Tcp, 80),
        new(KillSwitchPort.Tcp, 443),
        new(KillSwitchPort.Udp, 443),
    ];

    /// <summary>
    /// At most this many server addresses get an allowance; a name with more addresses than that
    /// is not a VPN server, and the plan must stay small enough for Windows to take in one go.
    /// </summary>
    public const int MaxServerAddresses = 64;

    /// <summary>
    /// At most this many own ports per server address; more than that is a range, and the server
    /// keeps the allowance on every port.
    /// </summary>
    public const int MaxServerPorts = 8;

    public static Func<IKillSwitchFirewall> CreateFirewall { get; set; } = CreateDefaultFirewall;

    /// <summary>The LUID of the adapter with that name, or null when there is none.</summary>
    public static Func<string, ulong?> FindInterfaceLuid { get; set; } = SvoRayWfp.FindInterfaceLuid;

    /// <summary>Programs whose traffic is the VPN itself.</summary>
    public static Func<IReadOnlyList<string>> FindTrustedApps { get; set; } = CachedTrustedApps;

    /// <summary>The VPN server's own addresses, which TUN keeps out of the tunnel.</summary>
    public static Func<IReadOnlyList<(IPAddress Address, byte Prefix)>> FindServerNetworks { get; set; } = DefaultServerNetworks;

    /// <summary>
    /// The ports of the server in use, per address (<see cref="SvoRayServerAddresses.CurrentPorts"/>).
    /// An address without an entry is allowed on every port.
    /// </summary>
    public static Func<IReadOnlyDictionary<IPAddress, IReadOnlyList<KillSwitchPort>>> FindServerPorts { get; set; } = DefaultServerPorts;

    /// <summary>
    /// True when the user lets other programs reach the server's addresses over SSH as well
    /// (<see cref="SvoRayItem.KillSwitchServerSsh"/>, for experts): <see cref="SshPort"/> joins the
    /// known ports of every address. An address without known ports is open on every port anyway.
    /// </summary>
    public static Func<bool> ServerSsh { get; set; } = DefaultServerSsh;

    /// <summary>SSH, for <see cref="ServerSsh"/>.</summary>
    public static readonly KillSwitchPort SshPort = new(KillSwitchPort.Tcp, 22);

    private static readonly Lock _lock = new();
    private static IKillSwitchFirewall? _firewall;
    private static string? _appliedKey;
    private static string? _failedKey;

    public static bool IsEngaged
    {
        get
        {
            lock (_lock)
            {
                return _firewall is not null;
            }
        }
    }

    /// <summary>
    /// The filters for the given trusted programs and tunnel adapters, the same on all four layers
    /// apart from DHCP's ports and addresses and DNS, which only outgoing traffic needs.
    /// </summary>
    /// <param name="serverNetworks">
    /// The VPN server's addresses; only single hosts are taken. TUN routes them past the tunnel, or
    /// the core would send its own connection into itself, so any program that connects to the
    /// server - some providers answer a blocked service's name with the server's address and serve
    /// it there - goes out directly. That reveals nothing the core's own connection does not, so it
    /// is let through.
    /// </param>
    /// <param name="serverPorts">
    /// The server's ports per address. An address listed here is allowed on those ports and on
    /// <see cref="ServerWebPorts"/> only; any other address on every port, as before ports were
    /// known - for a server type whose ports SvoRay cannot tell for sure, a narrower allowance could
    /// cut off a connection that works.
    /// </param>
    public static IReadOnlyList<KillSwitchFilter> Plan(
        IEnumerable<string> trustedApps,
        IEnumerable<ulong> tunnelInterfaces,
        IEnumerable<(IPAddress Address, byte Prefix)>? serverNetworks = null,
        IReadOnlyDictionary<IPAddress, IReadOnlyList<KillSwitchPort>>? serverPorts = null)
    {
        var apps = trustedApps.ToList();
        var tunnels = tunnelInterfaces.ToList();
        var servers = ServerHosts(serverNetworks)
            .Select(address => (Address: address, Ports: AllowedServerPorts(address, serverPorts)))
            .ToList();
        var filters = new List<KillSwitchFilter>();

        foreach (var layer in Enum.GetValues<KillSwitchLayer>())
        {
            var v6 = layer is KillSwitchLayer.ConnectV6 or KillSwitchLayer.AcceptV6;
            var outgoing = layer is KillSwitchLayer.ConnectV4 or KillSwitchLayer.ConnectV6;

            filters.Add(Permit("Loopback", layer, PermitWeight, new KillSwitchCondition.Loopback()));
            foreach (var luid in tunnels)
            {
                filters.Add(Permit("VPN tunnel", layer, PermitWeight, new KillSwitchCondition.Interface(luid)));
            }
            foreach (var app in apps)
            {
                filters.Add(Permit("VPN program", layer, PermitWeight, new KillSwitchCondition.Application(app)));
            }
            foreach (var (address, ports) in servers.Where(s => (s.Address.AddressFamily == AddressFamily.InterNetworkV6) == v6))
            {
                var host = new KillSwitchCondition.RemoteNetwork(address, (byte)(v6 ? 128 : 32));
                if (ports is null)
                {
                    filters.Add(Permit("VPN server", layer, PermitWeight, host));
                    continue;
                }
                foreach (var port in ports)
                {
                    filters.Add(Permit("VPN server", layer, PermitWeight, host,
                        new KillSwitchCondition.Protocol(port.Protocol),
                        new KillSwitchCondition.RemotePort(port.Port)));
                }
            }

            AddDhcp(filters, layer, v6, outgoing);

            if (outgoing)
            {
                filters.Add(Block("DNS outside the VPN", layer, DnsBlockWeight,
                    new KillSwitchCondition.Protocol(Udp), new KillSwitchCondition.RemotePort(53)));
                filters.Add(Block("DNS outside the VPN", layer, DnsBlockWeight,
                    new KillSwitchCondition.Protocol(Tcp), new KillSwitchCondition.RemotePort(53)));
            }

            foreach (var (address, prefix) in v6 ? LocalNetworksV6 : LocalNetworksV4)
            {
                filters.Add(Permit("Local network", layer, LanWeight,
                    new KillSwitchCondition.RemoteNetwork(address, prefix)));
            }

            filters.Add(Block("Everything else", layer, BlockWeight));
        }

        return filters;
    }

    /// <summary>
    /// Single hosts only (a range is never the server), without the unspecified and broadcast
    /// addresses, each once, and at most <see cref="MaxServerAddresses"/> of them.
    /// </summary>
    private static List<IPAddress> ServerHosts(IEnumerable<(IPAddress Address, byte Prefix)>? networks)
    {
        return (networks ?? [])
            .Where(n => n.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
            .Where(n => n.Prefix == (n.Address.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32))
            .Select(n => n.Address)
            .Where(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any) && !a.Equals(IPAddress.Broadcast))
            .Distinct()
            .Take(MaxServerAddresses)
            .ToList();
    }

    /// <summary>
    /// The ports a server address is allowed on: its own and <see cref="ServerWebPorts"/>, or null
    /// for every port when its own are unknown, empty, invalid or too many.
    /// </summary>
    private static List<KillSwitchPort>? AllowedServerPorts(
        IPAddress address,
        IReadOnlyDictionary<IPAddress, IReadOnlyList<KillSwitchPort>>? serverPorts)
    {
        if (serverPorts is null || !serverPorts.TryGetValue(address, out var own) || own is null || own.Count == 0)
        {
            return null;
        }
        var valid = own.Distinct().ToList();
        if (valid.Count > MaxServerPorts
            || valid.Any(p => p.Port == 0 || p.Protocol is not (KillSwitchPort.Tcp or KillSwitchPort.Udp)))
        {
            return null;
        }
        return valid
            .Concat(ServerWebPorts)
            .Distinct()
            .OrderBy(p => p.Protocol)
            .ThenBy(p => p.Port)
            .ToList();
    }

    /// <summary>
    /// The address lease, and the addresses Windows' Mobile Hotspot hands out. Without the first
    /// the PC drops off its own network a few hours in; without the second, phones connected to
    /// the hotspot get no address.
    /// </summary>
    /// <remarks>
    /// Every allowance names the addresses DHCP uses but one: the answer to the PC's own IPv4
    /// request. It comes from the DHCP server or the ISP's relay, whose address can be public and
    /// is not known before the PC has an address of its own; its ports alone (from 67 to 68) are
    /// the condition, as in WireGuard's and Mullvad's kill switches. DHCPv6 answers come from
    /// link-local addresses.
    /// </remarks>
    private static void AddDhcp(List<KillSwitchFilter> filters, KillSwitchLayer layer, bool v6, bool outgoing)
    {
        var clientPort = (ushort)(v6 ? 546 : 68);
        var serverPort = (ushort)(v6 ? 547 : 67);

        // The PC as a client: local 68 (546) with remote 67 (547).
        IEnumerable<(IPAddress Address, byte Prefix)>? clientRemotes = (v6, outgoing) switch
        {
            (false, true) => DhcpNetworksV4,
            (false, false) => null,
            (true, true) => [DhcpServersV6, .. DhcpNetworksV6],
            (true, false) => DhcpNetworksV6,
        };
        AddDhcpRole("DHCP", filters, layer, clientPort, serverPort, clientRemotes);

        // The PC as a server (Mobile Hotspot): local 67 (547) with remote 68 (546). A client asks
        // from 0.0.0.0 before it has an address.
        IEnumerable<(IPAddress Address, byte Prefix)> serverRemotes = (v6, outgoing) switch
        {
            (false, true) => DhcpNetworksV4,
            (false, false) => [(IPAddress.Any, 32), .. LocalUnicastV4],
            _ => DhcpNetworksV6,
        };
        AddDhcpRole("DHCP server", filters, layer, serverPort, clientPort, serverRemotes);
    }

    private static void AddDhcpRole(
        string name,
        List<KillSwitchFilter> filters,
        KillSwitchLayer layer,
        ushort localPort,
        ushort remotePort,
        IEnumerable<(IPAddress Address, byte Prefix)>? remotes)
    {
        KillSwitchCondition[] ports =
        [
            new KillSwitchCondition.Protocol(Udp),
            new KillSwitchCondition.LocalPort(localPort),
            new KillSwitchCondition.RemotePort(remotePort),
        ];
        if (remotes is null)
        {
            filters.Add(Permit(name, layer, PermitWeight, ports));
            return;
        }
        foreach (var (address, prefix) in remotes)
        {
            filters.Add(Permit(name, layer, PermitWeight,
                [.. ports, new KillSwitchCondition.RemoteNetwork(address, prefix)]));
        }
    }

    /// <summary>
    /// Puts the kill switch up, or brings it up to date: the tunnel adapter appears only once the
    /// core is running and gets a new LUID when the core restarts, so this is called again on
    /// every state change and on a timer. Cheap when nothing changed.
    /// </summary>
    /// <param name="stillWanted">
    /// Asked inside the lock, before anything is applied: a call made on a background thread may
    /// reach the lock after <see cref="Disengage"/> has run, and must not put the filters back.
    /// </param>
    /// <returns>False when the filters could not be set.</returns>
    public static bool Engage(Func<bool>? stillWanted = null)
    {
        lock (_lock)
        {
            try
            {
                if (stillWanted is not null && !stillWanted())
                {
                    return true;
                }

                var apps = FindTrustedApps();
                var tunnels = TunnelAdapterNames
                    .Select(FindInterfaceLuid)
                    .OfType<ulong>()
                    .Distinct()
                    .Order()
                    .ToList();
                var servers = FindServerNetworks()
                    .DistinctBy(n => (n.Address.ToString(), n.Prefix))
                    .OrderBy(n => n.Address.ToString(), StringComparer.Ordinal)
                    .ToList();
                var ports = WithSsh(FindServerPorts(), ServerSsh());
                var key = string.Join('|', apps) + "#" + string.Join(',', tunnels)
                    + "#" + string.Join(',', servers.Select(n => $"{n.Address}/{n.Prefix}"
                        + (ports.TryGetValue(n.Address, out var p) && p is not null ? ":" + string.Join('+', p) : "")));
                if (_firewall is not null && !_firewall.IsIntact())
                {
                    // The filters are gone, so the old session is dropped and the filters put up again.
                    Logging.SaveLog($"{_tag}: the filters were removed by Windows (the firewall service restarted?); putting them back");
                    try
                    {
                        _firewall.Dispose();
                    }
                    catch (Exception ex)
                    {
                        Logging.SaveLog(_tag, ex);
                    }
                    _firewall = null;
                    _appliedKey = null;
                }
                if (_firewall is not null && key == _appliedKey)
                {
                    return true;
                }

                var fresh = _firewall is null;
                _firewall ??= CreateFirewall();
                if (!_firewall.Apply(Plan(apps, tunnels, servers, ports)))
                {
                    if (fresh)
                    {
                        _firewall.Dispose();
                        _firewall = null;
                    }
                    // Retried every 2 s: one line per filter set that fails, not one per retry.
                    if (key != _failedKey)
                    {
                        Logging.SaveLog($"{_tag}: could not apply the filters");
                        _failedKey = key;
                    }
                    return false;
                }

                // Program names only (no paths): enough to see that, say, the FreeTurn client is in.
                Logging.SaveLog($"{_tag}: {(fresh ? "on" : "updated")}, {apps.Count} programs ({string.Join(", ", apps.Select(Path.GetFileName))}), {tunnels.Count} tunnel adapters, {servers.Count} server addresses ({servers.Count(n => ports.ContainsKey(n.Address))} on known ports)");
                _appliedKey = key;
                _failedKey = null;
                return true;
            }
            catch (Exception ex)
            {
                Logging.SaveLog(_tag, ex);
                return false;
            }
        }
    }

    /// <summary>Takes every filter down; the internet works as without SvoRay.</summary>
    public static void Disengage()
    {
        lock (_lock)
        {
            _failedKey = null;
            if (_firewall is null)
            {
                return;
            }
            try
            {
                _firewall.Dispose();
                Logging.SaveLog($"{_tag}: off");
            }
            catch (Exception ex)
            {
                Logging.SaveLog(_tag, ex);
            }
            finally
            {
                _firewall = null;
                _appliedKey = null;
            }
        }
    }

    private static KillSwitchFilter Permit(string name, KillSwitchLayer layer, byte weight, params KillSwitchCondition[] conditions)
        => new(name, layer, true, weight, conditions);

    private static KillSwitchFilter Block(string name, KillSwitchLayer layer, byte weight, params KillSwitchCondition[] conditions)
        => new(name, layer, false, weight, conditions);

    private static IKillSwitchFirewall CreateDefaultFirewall()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The kill switch needs the Windows Filtering Platform.");
        }
        return new SvoRayWfp();
    }

    /// <summary>
    /// The server's addresses in every mode: those SvoRay keeps out of the tunnel for TUN, and the
    /// current server's as last resolved (<see cref="SvoRayServerAddresses"/>), which stay known
    /// while the kill switch blocks the lookup. Only single hosts are taken from the routes - a
    /// whole range typed into the advanced settings is not the server.
    /// </summary>
    private static IReadOnlyList<(IPAddress Address, byte Prefix)> DefaultServerNetworks()
    {
        var excluded = ParseServerNetworks(AppManager.Instance.Config?.TunModeItem?.RouteExcludeAddress);
        // The standbys of the automatic failover: the core may move to one of them on its own.
        var current = SvoRayServerAddresses.Current
            .Concat(SvoRayServerAddresses.Standbys.SelectMany(s => s.Addresses))
            .Select(a => (a, (byte)(a.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32)));
        return excluded.Concat(current).Distinct().ToList();
    }

    /// <summary>
    /// The current server's ports for each of its current addresses, read together so the two
    /// always belong to the same server; none while the ports are unknown. An address kept past
    /// TUN for an earlier server is not among them and stays allowed on every port.
    /// </summary>
    private static bool DefaultServerSsh() => AppManager.Instance.Config?.SvoRayItem?.KillSwitchServerSsh == true;

    /// <summary>The known ports, with <see cref="SshPort"/> added to each address when <paramref name="ssh"/> is set.</summary>
    public static IReadOnlyDictionary<IPAddress, IReadOnlyList<KillSwitchPort>> WithSsh(
        IReadOnlyDictionary<IPAddress, IReadOnlyList<KillSwitchPort>> ports, bool ssh)
    {
        if (!ssh)
        {
            return ports;
        }
        return ports.ToDictionary(
            entry => entry.Key,
            entry => (IReadOnlyList<KillSwitchPort>)(entry.Value ?? []).Append(SshPort).Distinct().ToList());
    }

    private static IReadOnlyDictionary<IPAddress, IReadOnlyList<KillSwitchPort>> DefaultServerPorts()
    {
        var (addresses, ports) = SvoRayServerAddresses.CurrentWithPorts;
        return SvoRayServerAddresses.PortsByAddress(
            new[] { (addresses, ports) }.Concat(SvoRayServerAddresses.Standbys));
    }

    public static IReadOnlyList<(IPAddress Address, byte Prefix)> ParseServerNetworks(IEnumerable<string>? routes)
    {
        var networks = new List<(IPAddress, byte)>();
        foreach (var route in routes ?? [])
        {
            var parts = route.Trim().Split('/');
            if (parts.Length is < 1 or > 2 || !IPAddress.TryParse(parts[0], out var address))
            {
                continue;
            }
            var hostPrefix = (byte)(address.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32);
            if (parts.Length == 2 && (!byte.TryParse(parts[1], out var prefix) || prefix != hostPrefix))
            {
                continue;
            }
            networks.Add((address, hostPrefix));
        }
        return networks;
    }

    /// <summary>
    /// SvoRay itself (its AmneziaWG relay talks to the server, and it updates subscriptions) and
    /// every program in the bin folder next to its EXE, which is where the cores are started from
    /// (<see cref="Utils.GetCoreBinPath"/>). Not the bin folder in the data folder: any program of
    /// the user can put an EXE there, and the kill switch would let it past. A program
    /// <see cref="SvoRayCoreGuard"/> refuses (its folder can be changed without admin rights) is
    /// left out too: SvoRay does not start it, and anything put in its place must not get through.
    /// </summary>
    internal static IReadOnlyList<string> DefaultTrustedApps()
    {
        var messages = new List<string>();
        var apps = ScanTrustedApps(messages);
        foreach (var message in messages)
        {
            Logging.SaveLog($"{_tag}: {message}");
        }
        return apps;
    }

    private static readonly SvoRayTrustedAppsCache _trustedApps = new(
        BinSignature,
        ScanTrustedApps,
        () => DateTime.UtcNow,
        TimeSpan.FromMinutes(5),
        message => Logging.SaveLog($"{_tag}: {message}"));

    /// <summary>
    /// <see cref="DefaultTrustedApps"/> kept until the bin folder changes: the timer asks every
    /// two seconds, and the search lists the folder and checks every program's rights.
    /// </summary>
    private static IReadOnlyList<string> CachedTrustedApps() => _trustedApps.Get();

    /// <summary>
    /// Changes whenever a file or folder is added to, removed from or changed in the bin folder
    /// (or the program itself is replaced): the write times of the program, the folder and every
    /// folder under it, which is a handful of entries, not a listing of every file.
    /// </summary>
    private static string BinSignature()
    {
        var parts = new List<string>();
        var exe = Utils.GetExePath();
        if (exe.IsNotEmpty() && File.Exists(exe))
        {
            parts.Add($"{exe}@{File.GetLastWriteTimeUtc(exe).Ticks}");
        }
        var bin = Utils.GetCoreBinPath("");
        if (Directory.Exists(bin))
        {
            parts.Add($"{bin}@{Directory.GetLastWriteTimeUtc(bin).Ticks}");
            foreach (var folder in Directory.EnumerateDirectories(bin, "*", SearchOption.AllDirectories).Take(256))
            {
                parts.Add($"{folder}@{Directory.GetLastWriteTimeUtc(folder).Ticks}");
            }
        }
        return string.Join('|', parts);
    }

    private static IReadOnlyList<string> ScanTrustedApps(List<string> messages)
    {
        var apps = new List<string>();
        var exe = Utils.GetExePath();
        if (exe.IsNotEmpty() && File.Exists(exe))
        {
            // The same rule for SvoRay itself: a copy in a folder the user's programs can change
            // (a ZIP unpacked into Downloads) could be swapped, and the swap would get through.
            if (SvoRayCoreGuard.FindProblem(exe) is { } problem)
            {
                messages.Add($"not trusting {Path.GetFileName(exe)}: {problem} can be changed without admin rights");
            }
            else
            {
                apps.Add(exe);
            }
        }

        try
        {
            var bin = Utils.GetCoreBinPath("");
            if (Directory.Exists(bin))
            {
                foreach (var core in Directory.EnumerateFiles(bin, "*.exe", SearchOption.AllDirectories).Take(64))
                {
                    if (SvoRayCoreGuard.FindProblem(core) is { } problem)
                    {
                        messages.Add($"not trusting {Path.GetFileName(core)}: {problem} can be changed without admin rights");
                        continue;
                    }
                    apps.Add(core);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            messages.Add($"could not list the cores: {ex.GetType().Name}");
        }

        // The FreeTurn client (bin\freeturn\freeturn-client.exe) is one of the programs above.
        return apps
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
