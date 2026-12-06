using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace v2rayN.Manager;

internal static class SvoRayService
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    [DllImport("iphlpapi.dll", CharSet = CharSet.Auto)]
    private static extern int GetBestInterface(uint destinationAddress, out uint bestInterfaceIndex);

    /// <summary>
    /// <see cref="ApplyWindowChrome"/> once the window has a handle, and again whenever the theme
    /// or the accent changes (SvoRayAdaptivePalette), until the window closes: the title bar is
    /// drawn by Windows and does not follow WPF's brushes by itself.
    /// </summary>
    /// <param name="frameCaption">Whether the title bar takes the frame colour (the main
    /// window's rail) rather than the background.</param>
    public static void FollowWindowChrome(Window window, bool frameCaption = false)
    {
        void Apply() => ApplyWindowChrome(window, frameCaption ? SvoRayPalette.FrameColor : null);
        void OnChanged(object? sender, EventArgs e) => window.Dispatcher.BeginInvoke(Apply);

        // Subscribed only once the window is up: a window made but never shown (its owner
        // not shown yet, say) would otherwise stay referenced by the palette for good.
        window.SourceInitialized += (_, _) =>
        {
            Apply();
            SvoRayAdaptivePalette.Current.Changed += OnChanged;
        };
        window.Closed += (_, _) => SvoRayAdaptivePalette.Current.Changed -= OnChanged;
    }

    /// <summary>
    /// Rounded window chrome in the theme's mode whose title bar takes the app's own background,
    /// so the frame and the content read as one surface. All of it is drawn by the desktop
    /// compositor, which costs the app nothing per frame - unlike the blurred glows the previous
    /// look used. The main window passes the colour of its navigation rail instead: the title
    /// bar and the rail then make one frame around the page (MainWindow.xaml, PageFrame).
    /// </summary>
    public static void ApplyWindowChrome(Window window, System.Windows.Media.Color? captionColor = null)
    {
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            var dark = SvoRayAdaptivePalette.Current.IsDark;
            var darkMode = dark ? 1 : 0;
            var rounded = 2;
            var caption = ToColorRef(captionColor ?? SvoRayPalette.BackgroundColor);
            var border = ToColorRef(dark ? SvoRayPalette.SurfaceColor : SvoRayAdaptivePalette.Current.Border);
            var text = ToColorRef(dark
                ? System.Windows.Media.Color.FromRgb(0xC9, 0xCD, 0xD6)
                : System.Windows.Media.Color.FromRgb(0x2B, 0x30, 0x3A));
            _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));
            _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref rounded, sizeof(int));
            // Ignored before Windows 11; the light or dark title bar above is the fallback there.
            _ = DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));
            _ = DwmSetWindowAttribute(handle, DwmwaBorderColor, ref border, sizeof(int));
            _ = DwmSetWindowAttribute(handle, DwmwaTextColor, ref text, sizeof(int));
        }
        catch
        {
            // Older Windows: the default frame stays, the content is unaffected.
        }
    }

    private static int ToColorRef(System.Windows.Media.Color color) => color.R | (color.G << 8) | (color.B << 16);

    /// <summary>
    /// Writes everything the selected simple mode needs into the config. The caller then flips
    /// the switch the mode actually uses - the TUN flag or the system proxy - through the
    /// status bar view model, so the shared v2rayN plumbing stays the single owner of both.
    /// Every field written here is listed in SvoRaySettingsCatalog.WrittenOnConnect, so the pages
    /// show it read-only ("set by SvoRay"); a field added here goes there too. Keep the writes in
    /// the form "config.Item.Property = ...": a test reads this method's source and finds them by it.
    /// </summary>
    public static async Task PrepareAsync(Config config)
    {
        // The network's own addresses first: the direct DNS list ends with its servers, and local
        // names go to the router.
        var network = GetPreferredNetwork();
        SvoRayLocalNames.Set(network?.Gateway, network?.Dns ?? []);

        config.SimpleDNSItem.DirectDNS = SvoRayLocalNames.DirectDnsList();
        config.SimpleDNSItem.RemoteDNS = "https://1.1.1.1/dns-query";
        config.SimpleDNSItem.BootstrapDNS = "1.1.1.1";

        await SvoRayRoutingHandler.ApplyAsync(config);

        // The server's addresses: TUN keeps them past the tunnel, and the kill switch lets any
        // program reach them. While the switch holds, Windows' DNS is cut off and the last answer
        // stands in (see SvoRayServerAddresses).
        IReadOnlyList<IPAddress> serverAddresses = [];
        if (config.SvoRayItem.Mode == ESvoRayMode.Tun || config.SvoRayItem.KillSwitch)
        {
            serverAddresses = await ResolveServerAddressesAsync(config);
        }

        if (config.SvoRayItem.Mode == ESvoRayMode.Tun)
        {
            if (network is not null)
            {
                config.CoreBasicItem.BindInterface = network.Value.InterfaceName;
                config.CoreBasicItem.SendThrough = network.Value.LocalAddress;
                // Before the core starts: with forwarding on, its direct traffic would be lost.
                await SvoRayForwarding.SuspendAsync(config, network.Value.InterfaceName);
            }

            config.TunModeItem.AutoRoute = true;
            config.TunModeItem.StrictRoute = true;
            config.TunModeItem.EnableLegacyProtect = false;
            config.TunModeItem.EnableIPv6Address = false;
            config.TunModeItem.Stack = "gvisor";
            // 1500 unless the network carries less (PPPoE, mobile): see SvoRayTunMtu.
            config.TunModeItem.Mtu = SvoRayTunMtu.For(network?.Mtu);
            if (config.TunModeItem.Mtu != SvoRayTunMtu.Default)
            {
                Logging.SaveLog($"SvoRay network: the adapter's MTU is {network?.Mtu}, TUN MTU set to {config.TunModeItem.Mtu}");
            }

            config.TunModeItem.RouteExcludeAddress = EndpointRoutes(serverAddresses);
        }
        else
        {
            // Proxy mode reaches the server over the ordinary system route, so none of the TUN
            // bindings apply. Leaving them behind would pin the core to whichever adapter was
            // current the last time TUN ran, which breaks as soon as the user changes network.
            config.CoreBasicItem.BindInterface = string.Empty;
            config.CoreBasicItem.SendThrough = string.Empty;
            config.TunModeItem.RouteExcludeAddress = [];
        }

        await ConfigHandler.SaveConfig(config);
    }

    /// <summary>
    /// The addresses of the server in use and its ports, made current for the kill switch
    /// (<see cref="SvoRayServerAddresses"/>). Called on connect, and again after the automatic
    /// choice of the fastest server moved to another one, so the allowance follows the server.
    /// </summary>
    /// <param name="refresh">
    /// Ask again even while the kill switch holds, instead of using the last answer: after a
    /// change of network the server's address may be another one. The chain asks DNS over HTTPS
    /// first, which SvoRay's own process may do under the kill switch, and falls back to the
    /// last answer when nothing is found.
    /// </param>
    public static Task<IReadOnlyList<IPAddress>> ResolveServerAddressesAsync(Config config, bool refresh = false) =>
        ResolveServerAddressesAsync(config, refresh, allowRetry: true);

    private static async Task<IReadOnlyList<IPAddress>> ResolveServerAddressesAsync(Config config, bool refresh, bool allowRetry)
    {
        var server = await ConfigHandler.GetDefaultServer(config);
        static Task<IPAddress[]> Lookup(string host) => SvoRayDnsResolver.ResolveAsync(
            host,
            name => Dns.GetHostAddressesAsync(name).WaitAsync(TimeSpan.FromSeconds(5)),
            SvoRayDnsResolver.QueryDohAsync);
        var preferKnown = !refresh && SvoRayKillSwitch.IsEngaged;
        var found = await SvoRayServerAddresses.ResolveAsync(
            server?.Address,
            Lookup,
            preferKnown,
            ports: SvoRayKillSwitchServerPorts.For(server));
        // The automatic failover's standbys: the core may move to one of them on its own, so the
        // kill switch allows them too - them and no other server of the subscription.
        var standbys = await SvoRayAutoFailover.StandbysForAsync(server);
        await SvoRayServerAddresses.ResolveStandbysAsync(
            standbys.Select(p => ((string?)p.Address, SvoRayKillSwitchServerPorts.For(p))),
            Lookup,
            preferKnown);
        if (allowRetry && found.Count == 0 && server?.Address.IsNotEmpty() == true && !IPAddress.TryParse(server.Address, out _))
        {
            StartEmptyLookupRetry(config, server.Address);
        }
        return found;
    }

    private static int _lookupRetrying;

    /// <summary>
    /// The first lookup found nothing (no network yet at logon): tried again in the background
    /// with growing pauses, so the kill switch learns the server's address without a reconnect.
    /// One retry at a time; it ends when the server in use is another one.
    /// </summary>
    private static void StartEmptyLookupRetry(Config config, string host)
    {
        if (Interlocked.Exchange(ref _lookupRetrying, 1) == 1)
        {
            return;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                var found = await SvoRayServerAddresses.RetryWhileEmptyAsync(
                    () => ResolveServerAddressesAsync(config, refresh: true, allowRetry: false),
                    async () => string.Equals((await ConfigHandler.GetDefaultServer(config))?.Address, host, StringComparison.OrdinalIgnoreCase),
                    SvoRayServerAddresses.RetryDelays,
                    Task.Delay);
                Logging.SaveLog(found
                    ? "SvoRay server address: found after a retry"
                    : "SvoRay server address: still not found, giving up until the next connect");
            }
            catch (Exception ex)
            {
                Logging.SaveLog("SvoRay server address retry", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _lookupRetrying, 0);
            }
        });
    }

    /// <summary>Host routes for the server's IPv4 addresses; TUN here carries IPv4 only.</summary>
    public static List<string> EndpointRoutes(IEnumerable<IPAddress> addresses)
    {
        return addresses
            .Where(item => item.AddressFamily == AddressFamily.InterNetwork)
            .Select(item => $"{item}/32")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The other VPN whose adapter held the best route at the last connect in TUN, so the core went
    /// out through it (<see cref="SvoRayAdapterChoice.ForeignVpn"/>); null otherwise.
    /// </summary>
    public static string? LastForeignVpn { get; private set; }

    /// <summary>
    /// The adapters that are up, with their IPv4 default-route metrics, for
    /// <see cref="SvoRayOutboundAdapter"/>. Also the cores' own TUN adapters: the choice leaves
    /// them out itself.
    /// </summary>
    public static List<(SvoRayAdapter Adapter, NetworkInterface Interface)> ReadAdapters()
    {
        var metrics = ReadDefaultRouteMetrics();
        var found = new List<(SvoRayAdapter, NetworkInterface)>();
        foreach (var item in NetworkInterface.GetAllNetworkInterfaces())
        {
            try
            {
                if (item.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }
                var properties = item.GetIPProperties();
                IPv4InterfaceProperties? ipv4 = null;
                try
                {
                    ipv4 = properties.GetIPv4Properties();
                }
                catch (NetworkInformationException)
                {
                    // No IPv4 on this adapter.
                }
                int? index = ipv4?.Index;
                var addresses = properties.UnicastAddresses
                    .Select(a => a.Address)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                    .Select(a => a.ToString())
                    .ToList();
                var hasGateway = properties.GatewayAddresses.Any(gateway =>
                    gateway.Address.AddressFamily == AddressFamily.InterNetwork);
                int? metric = index is { } i && metrics.TryGetValue(i, out var m) ? m : null;
                found.Add((new SvoRayAdapter(item.Name, item.Description, item.NetworkInterfaceType, index, addresses,
                    hasGateway, metric, ipv4?.Mtu ?? 0), item));
            }
            catch (NetworkInformationException)
            {
                // An adapter that went away while being read.
            }
        }
        return found;
    }

    [DllImport("iphlpapi.dll")]
    private static extern int GetIpForwardTable(IntPtr table, ref int size, bool order);

    /// <summary>The size of MIB_IPFORWARDROW: fourteen DWORDs.</summary>
    private const int ForwardRowSize = 56;

    /// <summary>
    /// The lowest IPv4 default-route (0.0.0.0/0) metric per interface index. Since Windows Vista
    /// a route's dwForwardMetric1 is the route metric plus the interface metric, the value
    /// Windows compares routes by. Empty when the table cannot be read.
    /// </summary>
    private static Dictionary<int, int> ReadDefaultRouteMetrics()
    {
        var result = new Dictionary<int, int>();
        var buffer = IntPtr.Zero;
        try
        {
            var size = 0;
            _ = GetIpForwardTable(IntPtr.Zero, ref size, false);
            if (size <= 0)
            {
                return result;
            }
            buffer = Marshal.AllocHGlobal(size);
            if (GetIpForwardTable(buffer, ref size, false) != 0)
            {
                return result;
            }
            var count = Marshal.ReadInt32(buffer);
            for (var i = 0; i < count && 4 + ((i + 1) * ForwardRowSize) <= size; i++)
            {
                var row = buffer + 4 + (i * ForwardRowSize);
                var destination = Marshal.ReadInt32(row);
                var mask = Marshal.ReadInt32(row, 4);
                if (destination != 0 || mask != 0)
                {
                    continue;
                }
                var index = Marshal.ReadInt32(row, 16);
                var metric = Marshal.ReadInt32(row, 36);
                if (metric >= 0 && (!result.TryGetValue(index, out var known) || metric < known))
                {
                    result[index] = metric;
                }
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay network: reading the route table", ex);
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        return result;
    }

    private static (string InterfaceName, string LocalAddress, IPAddress? Gateway, List<IPAddress> Dns, int Mtu)? GetPreferredNetwork()
    {
        var adapters = ReadAdapters();

        int? bestIndex = null;
        try
        {
            var destinationBytes = IPAddress.Parse("1.1.1.1").GetAddressBytes();
            var destination = BitConverter.ToUInt32(destinationBytes, 0);
            if (GetBestInterface(destination, out var index) == 0)
            {
                bestIndex = (int)index;
            }
        }
        catch
        {
            // Fall back to SvoRay's own pick among the adapters with an IPv4 gateway.
        }

        var choice = SvoRayOutboundAdapter.Choose(adapters.Select(a => a.Adapter).ToList(), bestIndex);
        LastForeignVpn = choice.ForeignVpn;
        if (choice.ForeignVpn is { } vpn)
        {
            Logging.SaveLog($"SvoRay network: another VPN's adapter ({vpn}) holds the best route; the core goes out through it");
        }
        var preferred = adapters.FirstOrDefault(a => ReferenceEquals(a.Adapter, choice.Adapter)).Interface;
        if (preferred is null)
        {
            return null;
        }

        var localAddress = preferred.GetIPProperties().UnicastAddresses
            .Select(item => item.Address)
            .FirstOrDefault(item => item.AddressFamily == AddressFamily.InterNetwork
                && !IPAddress.IsLoopback(item));

        if (localAddress is null)
        {
            return null;
        }

        var properties = preferred.GetIPProperties();
        var gateway = properties.GatewayAddresses
            .Select(item => item.Address)
            .FirstOrDefault(item => item.AddressFamily == AddressFamily.InterNetwork && !item.Equals(IPAddress.Any));
        var dns = SvoRayLocalNames.UsableDns(properties.DnsAddresses);
        return (preferred.Name, localAddress.ToString(), gateway, dns, choice.Adapter!.Mtu);
    }
}
