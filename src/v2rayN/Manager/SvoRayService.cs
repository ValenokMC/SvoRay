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
            config.TunModeItem.Mtu = 1500;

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
        var found = await SvoRayServerAddresses.ResolveAsync(
            server?.Address,
            host => SvoRayDnsResolver.ResolveAsync(
                host,
                name => Dns.GetHostAddressesAsync(name).WaitAsync(TimeSpan.FromSeconds(5)),
                SvoRayDnsResolver.QueryDohAsync),
            preferKnown: !refresh && SvoRayKillSwitch.IsEngaged,
            ports: SvoRayKillSwitchServerPorts.For(server));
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

    private static (string InterfaceName, string LocalAddress, IPAddress? Gateway, List<IPAddress> Dns)? GetPreferredNetwork()
    {
        var interfaces = NetworkInterface.GetAllNetworkInterfaces()
            .Where(item => item.OperationalStatus == OperationalStatus.Up)
            .Where(item => item.NetworkInterfaceType is not NetworkInterfaceType.Loopback
                and not NetworkInterfaceType.Tunnel)
            // Wintun adapters do not report the Tunnel type; one may linger after a disconnect.
            .Where(item => !SvoRayNetworkChange.IsTunnelAdapter(item.Name))
            .ToList();

        NetworkInterface? preferred = null;
        try
        {
            var destinationBytes = IPAddress.Parse("1.1.1.1").GetAddressBytes();
            var destination = BitConverter.ToUInt32(destinationBytes, 0);
            if (GetBestInterface(destination, out var index) == 0)
            {
                preferred = interfaces.FirstOrDefault(item =>
                    item.GetIPProperties().GetIPv4Properties()?.Index == index);
            }
        }
        catch
        {
            // Fall back to the first active adapter with an IPv4 gateway.
        }

        preferred ??= interfaces.FirstOrDefault(item =>
            item.GetIPProperties().GatewayAddresses.Any(gateway =>
                gateway.Address.AddressFamily == AddressFamily.InterNetwork));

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
        return (preferred.Name, localAddress.ToString(), gateway, dns);
    }
}
