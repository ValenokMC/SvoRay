namespace ServiceLib.Enums;

/// <summary>
/// What a server list draws in front of a server's name when the name has no country flag, so a
/// server added on its own is told from the rest at a glance.
/// </summary>
public enum ESvoRayServerIcon
{
    /// <summary>The name has a flag; the list draws the flag.</summary>
    None,

    /// <summary>A WireGuard server, Cloudflare WARP among them.</summary>
    WireGuard,

    /// <summary>A WireGuard server SvoRay reaches through the FreeTurn client (the relay of VK calls).</summary>
    FreeTurn,

    /// <summary>Any other server without a flag.</summary>
    Server,

    /// <summary>A subscription's automatic choice of its fastest server.</summary>
    Auto,
}
