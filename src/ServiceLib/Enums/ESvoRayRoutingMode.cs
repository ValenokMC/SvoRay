namespace ServiceLib.Enums;

/// <summary>
/// What the simple-mode domain list means.
/// </summary>
/// <remarks>
/// Stored in the config as a number. A value an older SvoRay does not know reads there as a
/// number outside the enum, which its rule builder treats like <see cref="BypassListed"/>, so a
/// downgrade keeps working rather than failing to load the config.
/// </remarks>
public enum ESvoRayRoutingMode
{
    /// <summary>Everything goes through the VPN except the listed domains.</summary>
    BypassListed = 0,

    /// <summary>Only the listed domains go through the VPN; everything else stays direct.</summary>
    ProxyListed = 1,

    /// <summary>
    /// The list is kept but not applied: only the server's rules and SvoRay's own ones remain,
    /// and everything else goes through the VPN.
    /// </summary>
    ListOff = 2
}
