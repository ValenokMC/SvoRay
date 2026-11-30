namespace ServiceLib.Common;

/// <summary>
/// Picks the icon a server list (home, the Servers page, the tray) draws for a server whose name
/// has no flag. Servers of a subscription usually carry a country flag; WARP, FreeTurn and servers
/// added by hand usually do not, and without a mark of their own they blended into the list.
/// </summary>
public static class SvoRayServerIcon
{
    public static ESvoRayServerIcon For(ProfileItemModel profile) =>
        For(profile.ConfigType, profile.ProtoExtra, SvoRayFlag.Split(profile.GetDisplayName()).Code);

    /// <param name="protoExtra">The profile's ProtoExtra JSON; null or empty for none.</param>
    /// <param name="flagCode">The country code of the flag in the name; null when the name has none.</param>
    public static ESvoRayServerIcon For(EConfigType configType, string? protoExtra, string? flagCode)
    {
        if (flagCode.IsNotEmpty())
        {
            return ESvoRayServerIcon.None;
        }
        if (configType != EConfigType.WireGuard)
        {
            return ESvoRayServerIcon.Server;
        }
        return IsFreeTurn(protoExtra) ? ESvoRayServerIcon.FreeTurn : ESvoRayServerIcon.WireGuard;
    }

    /// <summary>
    /// The same check the rest of SvoRay makes (<see cref="SvoRayFreeTurnFmt.IsFreeTurn"/>), on the
    /// extras read the same way they are stored, so a list never decides differently from the core.
    /// </summary>
    private static bool IsFreeTurn(string? protoExtra)
    {
        if (protoExtra.IsNullOrEmpty())
        {
            return false;
        }
        try
        {
            return SvoRayFreeTurnFmt.IsFreeTurn(new ProfileItem { ConfigType = EConfigType.WireGuard, ProtoExtra = protoExtra! });
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return false;
        }
    }
}
