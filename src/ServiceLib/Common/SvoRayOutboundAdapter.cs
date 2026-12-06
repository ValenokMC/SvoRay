namespace ServiceLib.Common;

/// <summary>
/// One network adapter that is up, as the choice of the adapter TUN's core sends from sees it.
/// </summary>
/// <param name="Name">The adapter's name ("Ethernet", "Wi-Fi").</param>
/// <param name="Description">The driver's description ("WireGuard Tunnel", "Intel(R) Wi-Fi 6 AX201").</param>
/// <param name="Type">What Windows reports the adapter as.</param>
/// <param name="Index">Its IPv4 interface index; null without IPv4.</param>
/// <param name="Addresses">Its IPv4 unicast addresses.</param>
/// <param name="HasIPv4Gateway">Whether it has an IPv4 default gateway.</param>
/// <param name="DefaultRouteMetric">
/// The lowest metric of its IPv4 default route (0.0.0.0/0), route and interface metric together,
/// as Windows compares them; null when it holds none or the table could not be read.
/// </param>
/// <param name="Mtu">Its IPv4 MTU; 0 or less when unknown.</param>
public sealed record SvoRayAdapter(
    string Name,
    string Description,
    NetworkInterfaceType Type,
    int? Index,
    IReadOnlyList<string> Addresses,
    bool HasIPv4Gateway,
    int? DefaultRouteMetric,
    int Mtu);

/// <summary>What an adapter is, for the choice of the one TUN's core sends from.</summary>
public enum ESvoRayAdapterKind
{
    /// <summary>A network of its own: Ethernet, Wi-Fi, a modem, PPPoE.</summary>
    Physical,

    /// <summary>Another VPN's adapter: WireGuard, OpenVPN, Tailscale, ZeroTier and the like.</summary>
    Vpn,

    /// <summary>A virtual machine host's adapter: Hyper-V (vEthernet), VirtualBox, VMware.</summary>
    VirtualMachine,
}

/// <summary>The adapter TUN's core sends from, and whether it is another VPN's.</summary>
/// <param name="Adapter">The adapter; null when there is no usable one.</param>
/// <param name="ForeignVpn">
/// The marker of the other VPN whose adapter holds the best route ("WireGuard", "Tailscale"),
/// when it does; null otherwise.
/// </param>
public sealed record SvoRayAdapterChoice(SvoRayAdapter? Adapter, string? ForeignVpn);

/// <summary>
/// Which adapter TUN's core sends its own traffic from (SvoRayService.PrepareAsync binds it there).
/// </summary>
/// <remarks>
/// The adapter Windows itself would use for the internet - the one holding the best route, as
/// <c>GetBestInterface</c> reports it - stays the choice, as it always was. When that is another
/// VPN's adapter, the core goes out through that VPN, as every other program does: binding past
/// it would either leak around the user's other VPN or be blocked by its own kill switch
/// (WireGuard's, for one, blocks everything outside its tunnel). That case is only reported
/// (<see cref="SvoRayAdapterChoice.ForeignVpn"/>), so the user knows the traffic goes through two
/// VPNs. Only when Windows names no usable adapter does SvoRay pick one itself: a physical one
/// before another VPN's, the lowest default-route metric first.
/// </remarks>
public static class SvoRayOutboundAdapter
{
    /// <summary>
    /// Words in an adapter's description or name that mark another VPN's adapter. Wintun and TAP
    /// are the drivers most VPN clients use; the rest name the clients themselves.
    /// </summary>
    private static readonly string[] VpnMarkers =
    [
        "WireGuard",
        "Wintun",
        "TAP-Windows",
        "TAP-Win32",
        "OpenVPN",
        "Tailscale",
        "ZeroTier",
        "AmneziaWG",
        "NordLynx",
        "Mullvad",
        "ProtonVPN",
        "AnyConnect",
        "PANGP",
        "Fortinet",
        "SoftEther",
        "Radmin VPN",
        "Hamachi",
    ];

    /// <summary>Words that mark a virtual machine host's adapter.</summary>
    private static readonly string[] VirtualMachineMarkers =
    [
        "Hyper-V Virtual Ethernet",
        "VirtualBox",
        "VMware",
    ];

    /// <summary>The VPN marker found in the adapter's description or name, or null.</summary>
    public static string? VpnMarker(string? name, string? description)
    {
        return VpnMarkers.FirstOrDefault(marker =>
            (description?.Contains(marker, StringComparison.OrdinalIgnoreCase) ?? false)
            || (name?.Contains(marker, StringComparison.OrdinalIgnoreCase) ?? false));
    }

    public static ESvoRayAdapterKind KindOf(SvoRayAdapter adapter)
    {
        if (VpnMarker(adapter.Name, adapter.Description) is not null)
        {
            return ESvoRayAdapterKind.Vpn;
        }
        var virtualMachine = adapter.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase)
            || VirtualMachineMarkers.Any(marker => adapter.Description.Contains(marker, StringComparison.OrdinalIgnoreCase));
        return virtualMachine ? ESvoRayAdapterKind.VirtualMachine : ESvoRayAdapterKind.Physical;
    }

    /// <summary>
    /// Whether the adapter may carry the core's traffic at all: not loopback, not a system tunnel
    /// (Teredo, 6to4), not the cores' own TUN adapters.
    /// </summary>
    public static bool IsUsable(SvoRayAdapter adapter)
    {
        return adapter.Type is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            && !SvoRayNetworkChange.IsTunnelAdapter(adapter.Name);
    }

    /// <summary>
    /// A virtual machine host's adapter counts as a network of its own only while it holds the
    /// default route: an external Hyper-V switch puts the PC's real network behind one.
    /// </summary>
    private static bool IsOwnNetwork(SvoRayAdapter adapter)
    {
        return KindOf(adapter) switch
        {
            ESvoRayAdapterKind.Physical => true,
            ESvoRayAdapterKind.VirtualMachine => adapter.DefaultRouteMetric is not null,
            _ => false,
        };
    }

    /// <summary>
    /// The adapter to send from: the one with interface index <paramref name="bestIndex"/> (the
    /// best route as Windows reports it) when it is usable; otherwise among the usable adapters
    /// with an IPv4 gateway, a network of its own before another VPN's or an idle virtual one,
    /// then the lowest default-route metric, then the order given.
    /// </summary>
    public static SvoRayAdapterChoice Choose(IReadOnlyList<SvoRayAdapter> adapters, int? bestIndex)
    {
        var usable = adapters.Where(IsUsable).ToList();
        if (bestIndex is { } index && usable.FirstOrDefault(a => a.Index == index) is { } best)
        {
            return new SvoRayAdapterChoice(best,
                KindOf(best) == ESvoRayAdapterKind.Vpn ? VpnMarker(best.Name, best.Description) : null);
        }

        var fallback = usable
            .Where(a => a.HasIPv4Gateway)
            .Select((adapter, order) => (Adapter: adapter, Order: order))
            .OrderBy(t => IsOwnNetwork(t.Adapter) ? 0 : 1)
            .ThenBy(t => t.Adapter.DefaultRouteMetric ?? int.MaxValue)
            .ThenBy(t => t.Order)
            .Select(t => t.Adapter)
            .FirstOrDefault();
        return new SvoRayAdapterChoice(fallback, null);
    }

    /// <summary>
    /// After a change of network while TUN is connected and the address the core was bound to is
    /// still there: a network of its own whose default route has a strictly lower metric than the
    /// bound adapter's - Ethernet plugged in while Wi-Fi is up - which Windows itself now prefers.
    /// Null when there is none, or when the core is bound to another VPN's adapter (that was the
    /// choice at connect and stays until that network goes), or the metrics are not known.
    /// </summary>
    public static SvoRayAdapter? BetterThanBound(IReadOnlyList<SvoRayAdapter> adapters, string? boundAddress)
    {
        if (boundAddress.IsNullOrEmpty())
        {
            return null;
        }
        var usable = adapters.Where(IsUsable).ToList();
        var bound = usable.FirstOrDefault(a => a.Addresses.Contains(boundAddress));
        if (bound is not { DefaultRouteMetric: { } boundMetric } || !IsOwnNetwork(bound))
        {
            return null;
        }
        return usable
            .Where(a => !ReferenceEquals(a, bound) && a.HasIPv4Gateway && a.Addresses.Count > 0 && IsOwnNetwork(a))
            .Where(a => a.DefaultRouteMetric < boundMetric)
            .OrderBy(a => a.DefaultRouteMetric)
            .FirstOrDefault();
    }

    /// <summary>
    /// The marker of another VPN whose adapter holds the default route with the lowest metric of
    /// all (the cores' own TUN adapters left out), or null. Some VPNs (OpenVPN's "def1") take the
    /// internet with two half routes instead, which only the best route at connect shows
    /// (<see cref="Choose"/>).
    /// </summary>
    public static string? ForeignVpnHoldingDefaultRoute(IReadOnlyList<SvoRayAdapter> adapters)
    {
        var lowest = adapters
            .Where(IsUsable)
            .Where(a => a.DefaultRouteMetric is not null)
            .OrderBy(a => a.DefaultRouteMetric)
            .FirstOrDefault();
        return lowest is not null && KindOf(lowest) == ESvoRayAdapterKind.Vpn
            ? VpnMarker(lowest.Name, lowest.Description)
            : null;
    }
}

/// <summary>The MTU of the TUN adapter (TunModeItem.Mtu), which SvoRay sets on connect.</summary>
/// <remarks>
/// 1500 everywhere, as before, unless the adapter the core sends from carries less: PPPoE (1492)
/// and many mobile links. There an application's full-size UDP datagram, wrapped once more by a
/// UDP-based server protocol (Hysteria2, TUIC, WireGuard and FreeTurn), no longer fits the link
/// and is lost; a TUN that is <see cref="Margin"/> smaller keeps the datagrams small enough.
/// TCP is not affected either way: the core ends it and opens its own connection.
/// </remarks>
public static class SvoRayTunMtu
{
    /// <summary>The MTU of the TUN adapter when the network carries 1500 or more, or is unknown.</summary>
    public const int Default = 1500;

    /// <summary>
    /// What a UDP-based server protocol adds to a datagram, rounded up: WireGuard over IPv6 adds
    /// 80 bytes, which is also why WireGuard's own MTU is 1420 on a 1500 network.
    /// </summary>
    public const int Margin = 80;

    /// <summary>The least MTU: IPv6 needs 1280.</summary>
    public const int Minimum = 1280;

    /// <summary>The TUN MTU for a network adapter with MTU <paramref name="adapterMtu"/>.</summary>
    public static int For(int? adapterMtu)
    {
        if (adapterMtu is not { } mtu || mtu <= 0 || mtu >= Default)
        {
            return Default;
        }
        return Math.Max(Minimum, mtu - Margin);
    }
}
