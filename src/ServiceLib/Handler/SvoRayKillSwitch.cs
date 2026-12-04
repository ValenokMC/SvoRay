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
}

/// <summary>
/// Kill switch: while the user wants the VPN on, nothing reaches the internet except through it.
/// </summary>
/// <remarks>
/// Built on the Windows Filtering Platform, like the kill switches of WireGuard and Mullvad. A
/// block-all filter sits under a few exceptions: the tunnel adapter, the cores and SvoRay itself
/// (they carry the VPN and the "direct" routes: game mode, the domain list, the server's rules),
/// loopback (the local proxy port), DHCP and the local network. DNS to the local network is not an
/// exception - a router forwards it to the provider, which would show every site the PC opens.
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

    /// <summary>Private, link-local and multicast ranges: printers, the router's page, a NAS.</summary>
    public static readonly (IPAddress Address, byte Prefix)[] LocalNetworksV4 =
    [
        (IPAddress.Parse("10.0.0.0"), 8),
        (IPAddress.Parse("172.16.0.0"), 12),
        (IPAddress.Parse("192.168.0.0"), 16),
        (IPAddress.Parse("169.254.0.0"), 16),
        (IPAddress.Parse("224.0.0.0"), 4),
        (IPAddress.Parse("255.255.255.255"), 32),
    ];

    public static readonly (IPAddress Address, byte Prefix)[] LocalNetworksV6 =
    [
        (IPAddress.Parse("fe80::"), 10),
        (IPAddress.Parse("fc00::"), 7),
        (IPAddress.Parse("ff00::"), 8),
    ];

    public static Func<IKillSwitchFirewall> CreateFirewall { get; set; } = CreateDefaultFirewall;

    /// <summary>The LUID of the adapter with that name, or null when there is none.</summary>
    public static Func<string, ulong?> FindInterfaceLuid { get; set; } = SvoRayWfp.FindInterfaceLuid;

    /// <summary>Programs whose traffic is the VPN itself.</summary>
    public static Func<IReadOnlyList<string>> FindTrustedApps { get; set; } = DefaultTrustedApps;

    /// <summary>The VPN server's own addresses, which TUN keeps out of the tunnel.</summary>
    public static Func<IReadOnlyList<(IPAddress Address, byte Prefix)>> FindServerNetworks { get; set; } = DefaultServerNetworks;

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
    /// apart from DHCP's ports and DNS, which only outgoing traffic needs.
    /// </summary>
    /// <param name="serverNetworks">
    /// The VPN server's addresses. TUN routes them past the tunnel, or the core would send its
    /// own connection into itself, so any program that connects to the server - some providers
    /// answer a blocked service's name with the server's address and serve it there - goes out
    /// directly. That reveals nothing the core's own connection does not, so it is let through.
    /// </param>
    public static IReadOnlyList<KillSwitchFilter> Plan(
        IEnumerable<string> trustedApps,
        IEnumerable<ulong> tunnelInterfaces,
        IEnumerable<(IPAddress Address, byte Prefix)>? serverNetworks = null)
    {
        var apps = trustedApps.ToList();
        var tunnels = tunnelInterfaces.ToList();
        var servers = (serverNetworks ?? []).ToList();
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
            foreach (var (address, prefix) in servers.Where(n => (n.Address.AddressFamily == AddressFamily.InterNetworkV6) == v6))
            {
                filters.Add(Permit("VPN server", layer, PermitWeight, new KillSwitchCondition.RemoteNetwork(address, prefix)));
            }

            // The address lease: without it the PC drops off its own network a few hours in.
            filters.Add(Permit("DHCP", layer, PermitWeight,
                new KillSwitchCondition.Protocol(Udp),
                new KillSwitchCondition.LocalPort((ushort)(v6 ? 546 : 68)),
                new KillSwitchCondition.RemotePort((ushort)(v6 ? 547 : 67))));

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
    /// Puts the kill switch up, or brings it up to date: the tunnel adapter appears only once the
    /// core is running and gets a new LUID when the core restarts, so this is called again on
    /// every state change and on a timer. Cheap when nothing changed.
    /// </summary>
    /// <returns>False when the filters could not be set.</returns>
    public static bool Engage()
    {
        lock (_lock)
        {
            try
            {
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
                var key = string.Join('|', apps) + "#" + string.Join(',', tunnels)
                    + "#" + string.Join(',', servers.Select(n => $"{n.Address}/{n.Prefix}"));
                if (_firewall is not null && key == _appliedKey)
                {
                    return true;
                }

                var fresh = _firewall is null;
                _firewall ??= CreateFirewall();
                if (!_firewall.Apply(Plan(apps, tunnels, servers)))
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
                Logging.SaveLog($"{_tag}: {(fresh ? "on" : "updated")}, {apps.Count} programs ({string.Join(", ", apps.Select(Path.GetFileName))}), {tunnels.Count} tunnel adapters, {servers.Count} server addresses");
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
        var current = SvoRayServerAddresses.Current
            .Select(a => (a, (byte)(a.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32)));
        return excluded.Concat(current).Distinct().ToList();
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
        var apps = new List<string>();
        var exe = Utils.GetExePath();
        if (exe.IsNotEmpty() && File.Exists(exe))
        {
            apps.Add(exe);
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
                        Logging.SaveLog($"{_tag}: not trusting {Path.GetFileName(core)}: {problem} can be changed without admin rights");
                        continue;
                    }
                    apps.Add(core);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logging.SaveLog($"{_tag}: could not list the cores: {ex.GetType().Name}");
        }

        // The FreeTurn client (bin\freeturn\freeturn-client.exe) is one of the programs above.
        return apps
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
