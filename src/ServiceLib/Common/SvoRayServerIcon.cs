namespace ServiceLib.Common;

/// <summary>
/// Picks the icon a server list (home, the Servers page, the tray) draws for a server whose name
/// has no flag. Servers of a subscription usually carry a country flag; WARP, FreeTurn and servers
/// added by hand usually do not, and without a mark of their own they blended into the list.
/// </summary>
public static class SvoRayServerIcon
{
    /// <summary>
    /// The key of a FreeTurn profile's link in the profile's protocol extras. Read from the JSON
    /// rather than through <see cref="ProtocolExtraItem"/> so the lists need nothing but the
    /// stored text.
    /// </summary>
    // TODO(#53): once FreeTurn is merged (https://github.com/ValenokMC/SvoRay/pull/53), use
    // nameof(ProtocolExtraItem.FreeTurnLink) here, or its own SvoRayFreeTurnFmt.IsFreeTurn check,
    // instead of this hand-typed, case-sensitive key.
    public const string FreeTurnLinkKey = "FreeTurnLink";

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
        return HasFreeTurnLink(protoExtra) ? ESvoRayServerIcon.FreeTurn : ESvoRayServerIcon.WireGuard;
    }

    private static bool HasFreeTurnLink(string? protoExtra)
    {
        if (protoExtra.IsNullOrEmpty() || !protoExtra!.Contains(FreeTurnLinkKey, StringComparison.Ordinal))
        {
            return false;
        }
        try
        {
            return JsonUtils.ParseJson(protoExtra) is JsonObject extra
                && extra[FreeTurnLinkKey] is JsonValue link
                && link.TryGetValue<string>(out var text)
                && text.IsNotEmpty();
        }
        catch (Exception)
        {
            return false;
        }
    }
}
