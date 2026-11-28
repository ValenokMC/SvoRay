namespace ServiceLib.Handler.Fmt;

/// <summary>
/// Turns a <c>freeturn://</c> link into a WireGuard profile and back. The profile keeps the
/// WireGuard config of the link in its usual fields and the rest of the link in
/// <see cref="ProtocolExtraItem.FreeTurnLink"/>; <see cref="SvoRayFreeTurnManager"/> then points
/// the core at the local FreeTurn client instead of the server.
/// </summary>
public static class SvoRayFreeTurnFmt
{
    public const string DefaultRemarks = "FreeTurn";

    public static bool IsFreeTurn(ProfileItem? item)
    {
        return item?.ConfigType == EConfigType.WireGuard && item.GetProtocolExtra().FreeTurnLink.IsNotEmpty();
    }

    /// <summary>The FreeTurn part of a profile; null for any other profile or a link that no longer reads.</summary>
    public static SvoRayFreeTurnLink? GetLink(ProfileItem? item)
    {
        if (!IsFreeTurn(item))
        {
            return null;
        }
        return SvoRayFreeTurnLink.TryParse(item!.GetProtocolExtra().FreeTurnLink, out var link, out _) ? link : null;
    }

    public static ProfileItem? Resolve(string str, out string msg)
    {
        if (!SvoRayFreeTurnLink.TryParse(str, out var link, out msg))
        {
            return null;
        }
        if (link!.WireGuardConfig.IsNullOrEmpty())
        {
            // A link for the TCP mode or for a separate WireGuard client carries no config to run.
            msg = ResUI.SvoRayFreeTurnNoWireGuard;
            return null;
        }

        var resolved = WireguardFmt.ResolveConfig(WithEndpoint(link.WireGuardConfig!), out var unsupportedAmnezia);
        var item = resolved?.FirstOrDefault();
        if (unsupportedAmnezia || item is null || item.GetProtocolExtra().AwgJc is not null)
        {
            // The FreeTurn server hands the packets to plain WireGuard; decoys would never reach it.
            msg = unsupportedAmnezia || item?.GetProtocolExtra().AwgJc is not null
                ? ResUI.SvoRayFreeTurnAmneziaUnsupported
                : ResUI.SvoRayFreeTurnNoWireGuard;
            return null;
        }

        SvoRayFreeTurnLink.TrySplitPeer(link.Peer, out var host, out var port);
        item.Remarks = link.Name ?? DefaultRemarks;
        item.Address = host;
        item.Port = port;
        item.SetProtocolExtra(item.GetProtocolExtra() with
        {
            FreeTurnLink = link.ToLink(),
            FreeTurnCallLink = link.CallLink,
        });
        msg = string.Empty;
        return item;
    }

    /// <summary>The profile as a <c>freeturn://</c> link again, without the private call link.</summary>
    public static string? ToUri(ProfileItem? item)
    {
        return GetLink(item)?.ToShareLink(BuildWireGuardConfig(item!));
    }

    /// <summary>The WireGuard config of a profile, aimed at the FreeTurn client's default local port.</summary>
    public static string BuildWireGuardConfig(ProfileItem item)
    {
        var extra = item.GetProtocolExtra();
        var sb = new StringBuilder();
        sb.AppendLine("[Interface]");
        sb.AppendLine($"PrivateKey = {item.Password}");
        AppendIf(sb, "Address", extra.WgInterfaceAddress);
        AppendIf(sb, "DNS", extra.WgDns);
        if (extra.WgMtu > 0)
        {
            sb.AppendLine($"MTU = {extra.WgMtu}");
        }
        sb.AppendLine();
        sb.AppendLine("[Peer]");
        AppendIf(sb, "PublicKey", extra.WgPublicKey);
        AppendIf(sb, "PresharedKey", extra.WgPresharedKey);
        sb.AppendLine("AllowedIPs = 0.0.0.0/0, ::/0");
        sb.AppendLine($"Endpoint = {SvoRayFreeTurnLink.DefaultWireGuardEndpoint}");
        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// The config a FreeTurn link carries may leave the endpoint out (the client fills in its
    /// own local port); the WireGuard reader skips a peer without one.
    /// </summary>
    private static string WithEndpoint(string config)
    {
        if (Regex.IsMatch(config, @"^\s*Endpoint\s*=", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            return config;
        }
        return Regex.Replace(config, @"^([ \t]*\[Peer\][ \t]*)(?=\r?$)", $"$1\nEndpoint = {SvoRayFreeTurnLink.DefaultWireGuardEndpoint}",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
    }

    private static void AppendIf(StringBuilder sb, string key, string? value)
    {
        if (value.IsNotEmpty())
        {
            sb.AppendLine($"{key} = {value}");
        }
    }
}
