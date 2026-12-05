namespace ServiceLib.Common;

/// <summary>
/// Notices that the network TUN was connected through is gone.
/// </summary>
/// <remarks>
/// In TUN the core sends its traffic from the local address the adapter had at connect
/// (SvoRayService.PrepareAsync). After a move to another Wi-Fi, or a start before the network was
/// up, that address no longer exists and nothing gets through - DNS included - while the screen
/// still shows "connected". Reconnecting binds the core to the new address.
/// </remarks>
public static class SvoRayNetworkChange
{
    /// <summary>The TUN adapters of the cores: never the network a connection goes out through.</summary>
    private static readonly string[] TunnelAdapters = ["xray_tun", "singbox_tun"];

    /// <summary>How long after waking from sleep the network is given before it is looked at.</summary>
    public static readonly TimeSpan ResumeSettleDelay = TimeSpan.FromSeconds(5);

    /// <summary>An IPv4 address of an adapter that is up, and whether that adapter has a gateway.</summary>
    public readonly record struct LocalAddress(string Address, bool HasGateway);

    public static bool IsTunnelAdapter(string name) =>
        TunnelAdapters.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether to reconnect: the address the core is bound to is gone (or it had none), and there
    /// is a network to use instead. With no network at all there is nothing to reconnect to yet.
    /// </summary>
    public static bool NeedsReconnect(string? boundAddress, IReadOnlyCollection<LocalAddress> current)
    {
        return current.Any(a => a.HasGateway)
            && (boundAddress.IsNullOrEmpty() || current.All(a => a.Address != boundAddress));
    }

    /// <summary>
    /// Waits until there is an adapter with a default gateway - a usable network, not just an
    /// adapter that is up (a virtual one, such as Hyper-V's or WSL's, counts for "any network"
    /// from the first second). Gives up after <paramref name="cap"/>, and the caller goes on as
    /// it would have without the wait.
    /// </summary>
    /// <returns>True when a gateway appeared, false when the cap ran out.</returns>
    public static async Task<bool> WaitForGatewayAsync(
        Func<bool> hasGateway,
        TimeSpan cap,
        TimeSpan step,
        Func<TimeSpan, Task> delay)
    {
        var checks = step > TimeSpan.Zero ? (int)Math.Ceiling(cap / step) : 0;
        for (var i = 0; ; i++)
        {
            if (hasGateway())
            {
                return true;
            }
            if (i >= checks)
            {
                return false;
            }
            await delay(step);
        }
    }

    /// <summary>
    /// Names a set of addresses, so one that a reconnect did not help with is tried only once.
    /// </summary>
    public static string Signature(IEnumerable<LocalAddress> current) =>
        string.Join(',', current.Where(a => a.HasGateway).Select(a => a.Address).Order(StringComparer.Ordinal));

    public static List<LocalAddress> ReadLocalAddresses()
    {
        var found = new List<LocalAddress>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up
                || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel
                || IsTunnelAdapter(adapter.Name))
            {
                continue;
            }
            var properties = adapter.GetIPProperties();
            var hasGateway = properties.GatewayAddresses.Any(g =>
                g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            found.AddRange(properties.UnicastAddresses
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => new LocalAddress(a.Address.ToString(), hasGateway)));
        }
        return found;
    }
}
