namespace ServiceLib.Services.CoreConfig;

/// <summary>
/// The LAN port of either core (see <see cref="SvoRayLanAccess"/>): whether it opens, and the
/// routing rule that keeps it away from this computer itself.
/// </summary>
internal static class SvoRayLanInbound
{
    /// <summary>
    /// Whether the LAN port may open. Not on a "Public" network (said once per config, in the
    /// notices), and never without a login: a config that lost its password keeps the port shut.
    /// </summary>
    public static bool Allowed(InItem inbound, CoreConfigContext context)
    {
        if (!inbound.AllowLANConn)
        {
            return false;
        }
        if (context.IsPublicNetwork)
        {
            Logging.SaveLog("SvoRay LAN access: not opened on a network Windows marks Public");
            NoticeManager.Instance.SendMessageAndEnqueue(ResUI.SvoRayLanPausedPublic);
            return false;
        }
        if (!SvoRayLanAccess.HasCredentials(inbound))
        {
            Logging.SaveLog("SvoRay LAN access: not opened without a login and password");
            return false;
        }
        return true;
    }

    /// <summary>The TUN addresses the config gives the adapter, which may not exist yet.</summary>
    public static IEnumerable<string?> TunAddresses(Config config) =>
    [
        config.TunModeItem.IPv4Address.NullIfEmpty() ?? Global.TunIPv4Address.FirstOrDefault(),
        config.TunModeItem.IPv6Address.NullIfEmpty() ?? Global.TunIPv6Address.FirstOrDefault(),
    ];
}

public partial class CoreConfigV2rayService
{
    private bool SvoRayLanInboundAllowed(InItem inbound) => SvoRayLanInbound.Allowed(inbound, context);

    /// <summary>
    /// First in the routing: what comes in on the LAN port and is addressed to this computer
    /// (loopback, "localhost", its own addresses) is dropped. Two rules, as Xray ANDs a rule's
    /// domain and ip lists.
    /// </summary>
    private void GenSvoRayLanRouting()
    {
        var tag = SvoRayLanAccess.InboundTag;
        if (_coreConfig.inbounds?.Any(i => i.tag == tag) != true)
        {
            return;
        }
        var blocked = SvoRayLanAccess.BlockedAddresses(context.HostAddresses, SvoRayLanInbound.TunAddresses(_config));
        _coreConfig.routing.rules.InsertRange(0,
        [
            new() { inboundTag = [tag], ip = blocked, outboundTag = Global.BlockTag },
            new()
            {
                inboundTag = [tag],
                domain = [.. SvoRayLanAccess.LoopbackNames.Select(name => $"domain:{name}")],
                outboundTag = Global.BlockTag,
            },
        ]);
    }
}

public partial class CoreConfigSingboxService
{
    private bool SvoRayLanInboundAllowed(InItem inbound) => SvoRayLanInbound.Allowed(inbound, context);

    /// <summary>
    /// First in the routing: what comes in on the LAN port and is addressed to this computer
    /// (loopback, "localhost", its own addresses) is rejected. sing-box ORs a rule's domain and
    /// ip_cidr lists, so one rule does.
    /// </summary>
    private void GenSvoRayLanRouting()
    {
        var tag = SvoRayLanAccess.InboundTag;
        if (_coreConfig.inbounds?.Any(i => i.tag == tag) != true)
        {
            return;
        }
        _coreConfig.route.rules ??= [];
        _coreConfig.route.rules.Insert(0, new()
        {
            inbound = [tag],
            ip_cidr = SvoRayLanAccess.BlockedAddresses(context.HostAddresses, SvoRayLanInbound.TunAddresses(_config)),
            domain = [.. SvoRayLanAccess.LoopbackNames],
            domain_suffix = [.. SvoRayLanAccess.LoopbackNames.Select(name => $".{name}")],
            action = "reject",
        });
    }
}
