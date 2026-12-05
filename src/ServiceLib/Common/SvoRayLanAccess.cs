namespace ServiceLib.Common;

/// <summary>
/// "Access from the local network": other devices use this computer's proxy. It is only ever a
/// port of its own with a login (<see cref="EInboundProtocol.socks3"/>, the local port + 2); the
/// main port stays on loopback. What the LAN port may reach is narrowed in the cores' routing
/// (<see cref="BlockedAddresses"/>), and it is not opened at all on a network Windows marks
/// "Public" (<see cref="IsOnPublicNetwork"/>).
/// </summary>
public static class SvoRayLanAccess
{
    /// <summary>The login written when LAN access is switched on without one.</summary>
    public const string DefaultUser = "svoray";

    public const int PasswordLength = 16;

    /// <summary>
    /// The LAN port listens on every IPv4 address, not only the physical adapter's: the phone on
    /// Windows' Mobile Hotspot reaches it on the hotspot's own adapter (192.168.137.1), and a
    /// computer on both cable and Wi-Fi on either one. The password, the Public-network check and
    /// the routing block are what keep it from being an open proxy.
    /// </summary>
    public const string ListenAddress = "0.0.0.0";

    // No look-alike characters (0/O, 1/l/I), so it can be typed on a phone from the screen.
    private const string PasswordAlphabet = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string InboundTag => nameof(EInboundProtocol.socks3);

    /// <summary>Names that always mean this computer; matched by domain in the cores' routing.</summary>
    public static IReadOnlyList<string> LoopbackNames { get; } = ["localhost"];

    public static string GeneratePassword() =>
        RandomNumberGenerator.GetString(PasswordAlphabet, PasswordLength);

    public static bool HasCredentials(InItem inbound) =>
        inbound.User.IsNotEmpty() && inbound.Pass.IsNotEmpty();

    public static int Port(InItem inbound) => inbound.LocalPort + (int)EInboundProtocol.socks3;

    /// <summary>
    /// Makes switched-on LAN access what SvoRay supports: a port of its own with a login. Fills in
    /// the login and generates a password when they are missing. Returns whether anything changed.
    /// Switched off, nothing is touched.
    /// </summary>
    public static bool EnsureCredentials(InItem? inbound)
    {
        if (inbound is not { AllowLANConn: true })
        {
            return false;
        }
        var changed = false;
        if (!inbound.NewPort4LAN)
        {
            inbound.NewPort4LAN = true;
            changed = true;
        }
        if (inbound.User.IsNullOrEmpty())
        {
            inbound.User = DefaultUser;
            changed = true;
        }
        if (inbound.Pass.IsNullOrEmpty())
        {
            inbound.Pass = GeneratePassword();
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Where the LAN port must not lead: loopback, the unspecified addresses and every address of
    /// this computer (<paramref name="hostAddresses"/>, plus the TUN addresses, which may not exist
    /// yet when the config is built). As single-address prefixes for both cores.
    /// </summary>
    public static List<string> BlockedAddresses(IEnumerable<string> hostAddresses, IEnumerable<string?> tunAddresses)
    {
        var result = new List<string> { "127.0.0.0/8", "::1/128", "0.0.0.0/32", "::/128" };
        foreach (var text in hostAddresses.Concat(tunAddresses))
        {
            var address = text?.Split('/')[0].Trim();
            if (!IPAddress.TryParse(address, out var ip))
            {
                continue;
            }
            // Scope ids (fe80::1%12) are not part of a routing prefix.
            ip = new IPAddress(ip.GetAddressBytes());
            var prefix = $"{ip}/{(ip.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32)}";
            if (!result.Contains(prefix))
            {
                result.Add(prefix);
            }
        }
        return result;
    }

    /// <summary>The unicast addresses of this computer's adapters that are up.</summary>
    public static List<string> ReadHostAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(ni => ni.OperationalStatus == OperationalStatus.Up)
                .SelectMany(ni => ni.GetIPProperties().UnicastAddresses)
                .Select(ua => new IPAddress(ua.Address.GetAddressBytes()).ToString())
                .Distinct()
                .ToList();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay LAN access: reading the host addresses", ex);
            return [];
        }
    }

    /// <summary>
    /// Whether Windows marks a network this computer reaches the internet through as "Public"
    /// (hotel, café, airport, a network it has not been told to trust). SvoRay's own TUN adapters
    /// are left out, and so are networks without internet (Hyper-V and WSL switches are "Public"
    /// too). When Windows cannot be asked, the answer is "Public": LAN access then waits rather
    /// than opens.
    /// </summary>
    public static bool IsOnPublicNetwork()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }
        try
        {
            return SvoRayNetworkList.ReadInternetCategories(IsSvoRayTunAdapter)
                .Any(category => category == SvoRayNetworkList.CategoryPublic);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay LAN access: reading the network category", ex);
            return true;
        }
    }

    private static bool IsSvoRayTunAdapter(Guid adapterId)
    {
        var id = adapterId.ToString("B");
        return NetworkInterface.GetAllNetworkInterfaces()
            .Any(ni => string.Equals(ni.Id, id, StringComparison.OrdinalIgnoreCase)
                       && ni.Name is "xray_tun" or "singbox_tun");
    }
}
