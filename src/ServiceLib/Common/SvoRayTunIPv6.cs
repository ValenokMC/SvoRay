namespace ServiceLib.Common;

/// <summary>
/// Whether the core's DNS should leave IPv6 addresses out of its answers.
/// </summary>
/// <remarks>
/// On a network with IPv6 (a phone's hotspot, for one) TUN takes the IPv6 routes too, so nothing
/// goes past the VPN, but SvoRay gives the tunnel no IPv6 address and connections made over it
/// hang until they time out. Programs that try a site's IPv6 address first and do not fall back
/// quickly looked broken. With no such address in the answer they use IPv4 at once.
/// </remarks>
public static class SvoRayTunIPv6
{
    public static bool HideAddresses(CoreConfigContext context)
    {
        if (!context.IsTunEnabled
            || context.AppConfig.TunModeItem.EnableIPv6Address
            || !context.HasGlobalIPv6Address
            || context.IsServerIPv6Only)
        {
            return false;
        }

        // The user told the core to connect over IPv6 only: without the addresses it could not.
        var dns = context.SimpleDnsItem;
        return !IsIPv6Only(dns.Strategy4Freedom)
            && !IsIPv6Only(dns.Strategy4Proxy)
            && !IsIPv6Only(dns.Strategy4ProxyDial);
    }

    /// <summary>
    /// The server is known to have IPv6 addresses only. The kill switch makes the core look its
    /// server up itself, with the same DNS, so the addresses have to stay. Unknown is not "only".
    /// </summary>
    public static bool IsIPv6Only(IReadOnlyCollection<IPAddress> serverAddresses)
    {
        return serverAddresses.Count > 0
            && serverAddresses.All(a => a.AddressFamily == AddressFamily.InterNetworkV6);
    }

    private static bool IsIPv6Only(string? strategy)
    {
        return string.Equals(strategy, "UseIPv6", StringComparison.OrdinalIgnoreCase);
    }
}
