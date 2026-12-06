namespace ServiceLib.Common;

/// <summary>
/// Failover inside the running core for a subscription with "Auto (fastest)" on: the core is
/// generated with a few of the subscription's servers as standbys, checks them on its own, and
/// moves new connections to a standby the moment the server in use stops answering - no
/// reconnect, no restart, no gap in the kill switch. SvoRay still decides which server is
/// preferred (the "Auto" rounds, the moves to a clearly faster server, the other core's servers
/// when nothing on this core answers); the core only covers the time until SvoRay takes over the
/// standby it moved to as its own choice.
/// </summary>
/// <remarks>
/// <para>
/// Xray: the preferred server stays the <see cref="Global.ProxyTag"/> outbound (replaced in place
/// by the handler API on a switch) and the standbys are extra outbounds tagged
/// <see cref="StandbyPrefix"/>N. An observatory probes them all, and a <c>leastLoad</c> balancer
/// <see cref="XrayBalancerTag"/> takes the preferred server whenever it answers: the standbys
/// carry a cost so high that they win only when it does not. Every rule that pointed to the proxy
/// points to the balancer.
/// </para>
/// <para>
/// sing-box: the manual server selector is renamed <see cref="SingboxSelectorTag"/>, and an
/// <c>urltest</c> group takes the <see cref="Global.ProxyTag"/> tag, so every rule reaches it
/// unchanged. The selector comes first in the group, and a tolerance far above any real delay
/// keeps the group on it while it answers. sing-box does not move back by itself once it moved
/// to a standby; SvoRay takes the standby over as its choice, which ends the difference.
/// </para>
/// <para>
/// Only plain servers the same core runs take part: never WireGuard (and with it FreeTurn and
/// WARP), groups, chains, a pre-core, custom configs or a full config template. With the
/// automatic choice off the generated config is exactly what it was before.
/// </para>
/// </remarks>
public static class SvoRayAutoFailover
{
    /// <summary>
    /// Standbys besides the preferred server. Each one is probed through the server at every
    /// <see cref="ProbeInterval"/>, so the number stays small: a probe is one small HTTPS request.
    /// </summary>
    public const int MaxStandbys = 3;

    /// <summary>Tag prefix of the Xray standby outbounds. Not "proxy-": v2rayN treats those as its own.</summary>
    public const string StandbyPrefix = "svoray-standby-";

    /// <summary>The sing-box manual selector, under the <c>urltest</c> group that takes over its tag.</summary>
    public const string SingboxSelectorTag = Global.ProxyTag + "-select";

    /// <summary>The Xray balancer every proxy rule points to.</summary>
    public const string XrayBalancerTag = Global.ProxyTag + Global.BalancerTagSuffix;

    /// <summary>
    /// How often the core checks its servers. The "Auto" live check runs once a minute; this one
    /// runs twice as often, and a quarter as often on a metered connection (<see cref="SvoRayMetered"/>).
    /// </summary>
    public static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The cost of a standby in Xray's <c>leastLoad</c> balancer. The balancer ranks by delay times
    /// the cost: a standby can never beat the preferred server while that one answers at all.
    /// </summary>
    public const double XrayStandbyCost = 100_000_000;

    /// <summary>
    /// sing-box <c>urltest</c> tolerance, in milliseconds: far above any delay the core measures,
    /// so the group never leaves a server that answers for a faster one. It stays well under
    /// 65535 together with a delay, since sing-box adds the two as 16-bit numbers.
    /// </summary>
    public const int SingboxTolerance = 30_000;

    /// <summary>sing-box stops probing after this long without traffic, and starts again with the next connection.</summary>
    public const string SingboxIdleTimeout = "30m";

    /// <summary>Whether a config generated for <paramref name="context"/> gets the failover.</summary>
    public static bool Applies(CoreConfigContext context)
    {
        return context is { AutoFailover: true, SwitchCandidates.Count: > 1 }
            && context.RunCoreType is ECoreType.Xray or ECoreType.sing_box
            && !context.Node.ConfigType.IsComplexType()
            && context.Node.ConfigType != EConfigType.WireGuard
            && context.FullConfigTemplate is not { Enabled: true };
    }

    /// <summary>
    /// The standbys: the first <see cref="MaxStandbys"/> switch candidates, in their fixed order.
    /// They do not depend on which server is preferred, so a switch keeps the rest of the config
    /// the same and stays a switch in place; the preferred server may be one of them.
    /// </summary>
    public static List<ProfileItem> Standbys(IReadOnlyList<ProfileItem>? candidates)
    {
        return candidates is { Count: > 1 } ? candidates.Take(MaxStandbys).ToList() : [];
    }

    /// <summary>
    /// The standbys, other than the server itself, that a core started now for
    /// <paramref name="server"/> gets: for the kill switch, which must let the core reach them
    /// before it moves to one. Empty when its subscription has the automatic choice off.
    /// </summary>
    public static async Task<List<ProfileItem>> StandbysForAsync(ProfileItem? server)
    {
        if (server is null || server.Subid.IsNullOrEmpty() || server.ConfigType.IsComplexType()
            || server.ConfigType == EConfigType.WireGuard)
        {
            return [];
        }
        var sub = await AppManager.Instance.GetSubItem(server.Subid);
        if (sub is not { AutoFastest: true }
            || AppManager.Instance.GetCoreType(server, server.ConfigType) is not (ECoreType.Xray or ECoreType.sing_box))
        {
            return [];
        }
        var profiles = await AppManager.Instance.ProfileItems(server.Subid) ?? [];
        var candidates = ServerSwitchCandidates.Select(server, profiles,
            p => AppManager.Instance.GetCoreType(p, p.ConfigType));
        return Standbys(candidates).Where(p => p.IndexId != server.IndexId).ToList();
    }

    public static string StandbyTag(int index) => $"{StandbyPrefix}{index + 1}";

    /// <summary>The probe interval as the cores write it.</summary>
    public static string ProbeIntervalText(bool metered)
    {
        var interval = SvoRayMetered.Stretch(ProbeInterval, metered);
        return interval.TotalSeconds % 60 == 0 ? $"{(int)interval.TotalMinutes}m" : $"{(int)interval.TotalSeconds}s";
    }

    /// <summary>
    /// The probe target: the one SvoRay's own live check uses. It is reached through each server,
    /// never past the tunnel.
    /// </summary>
    public static string ProbeUrl(Config config)
    {
        var url = config.SpeedTestItem?.SpeedPingTestUrl;
        return url.IsNullOrEmpty() ? Global.SpeedPingTestUrls.First() : url!;
    }

    /// <summary>
    /// The servers of a running core with the failover, by the outbound tag the core reports:
    /// for Xray the proxy (the preferred server) and the standbys, for sing-box every server
    /// outbound (the selector and the group both end in one of them). Empty when the failover
    /// does not apply.
    /// </summary>
    public static Dictionary<string, string> Members(CoreConfigContext context)
    {
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Applies(context))
        {
            return members;
        }
        var candidates = context.SwitchCandidates!;
        if (context.RunCoreType == ECoreType.Xray)
        {
            members[Global.ProxyTag] = context.Node.IndexId;
            var standbys = Standbys(candidates);
            for (var i = 0; i < standbys.Count; i++)
            {
                members[StandbyTag(i)] = standbys[i].IndexId;
            }
            return members;
        }
        for (var i = 0; i < candidates.Count; i++)
        {
            members[ServerSwitchCandidates.OutboundTag(i)] = candidates[i].IndexId;
        }
        return members;
    }

    /// <summary>
    /// The server tag a sing-box group points to now, following the Clash API's <c>now</c> from
    /// the <see cref="Global.ProxyTag"/> group through the selector. Null when the chain does not end
    /// in one of <paramref name="members"/>.
    /// </summary>
    public static async Task<string?> ResolveSingboxNowAsync(IReadOnlyDictionary<string, string> members,
        Func<string, Task<string?>> nowOf)
    {
        var tag = Global.ProxyTag;
        for (var hop = 0; hop < 4; hop++)
        {
            if (members.ContainsKey(tag))
            {
                return tag;
            }
            var next = await nowOf(tag);
            if (next.IsNullOrEmpty() || next == tag)
            {
                return null;
            }
            tag = next!;
        }
        return members.ContainsKey(tag) ? tag : null;
    }

    /// <summary>
    /// The server the outbound <paramref name="tag"/> stands for; null for a tag that is not a
    /// member (direct, block, DNS) or unknown.
    /// </summary>
    public static string? ServerOf(IReadOnlyDictionary<string, string> members, string? tag)
    {
        return tag is not null && members.TryGetValue(tag, out var id) ? id : null;
    }
}
