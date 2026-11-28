namespace ServiceLib.Common;

/// <summary>Which servers a chip of the Servers page shows.</summary>
public enum ESvoRayServerChipKind
{
    /// <summary>Every server.</summary>
    All,

    /// <summary>The servers of one subscription.</summary>
    Subscription,

    /// <summary>The servers that belong to no subscription.</summary>
    Standalone
}

/// <summary>A chip above the server list: «All», one per subscription, then the standalone servers.</summary>
/// <param name="SubId">The subscription of a <see cref="ESvoRayServerChipKind.Subscription"/> chip.</param>
/// <param name="FlagCode">Lower-case country code of the flag in the subscription's name, drawn as a picture.</param>
public sealed record SvoRayServerChip(ESvoRayServerChipKind Kind, string? SubId, string Title, string? FlagCode);

/// <summary>How a measured delay reads on the list.</summary>
public enum ESvoRayDelayLevel
{
    /// <summary>Not tested.</summary>
    None,

    Fast,
    Usable,
    Slow,

    /// <summary>The test got no answer (v2rayN stores -1).</summary>
    Failed,

    /// <summary>A note from the test instead of a number, such as "testing…" or "skipped".</summary>
    Message
}

/// <summary>What the server editor of the Servers page is for a kind of server.</summary>
public enum ESvoRayServerEditor
{
    /// <summary>A server of one of the protocols (AddServerViewModel), edited in the side panel.</summary>
    Standard,

    /// <summary>A custom config file or a custom outbound (AddServer2ViewModel), edited in the side panel.</summary>
    Custom,

    /// <summary>A policy group or a proxy chain (AddGroupServerViewModel): still its own v2rayN window.</summary>
    Group
}

/// <summary>
/// The text of the Servers page's list, which is rows (flag, name, delay, speed) instead of
/// v2rayN's table: what a row and the server's side panel say, and which servers a chip shows.
/// The page and its menus call into the existing ProfilesViewModel for everything they do.
/// </summary>
public static class SvoRayServerRows
{
    /// <summary>Below this a delay is "fast", below <see cref="UsableDelay"/> "usable", slower is "slow".</summary>
    public const int FastDelay = 150;

    public const int UsableDelay = 400;

    /// <summary>The protocols of «Add → Manually», in the order of v2rayN's menu.</summary>
    public static IReadOnlyList<EConfigType> ManualProtocols { get; } =
    [
        EConfigType.VMess,
        EConfigType.VLESS,
        EConfigType.Shadowsocks,
        EConfigType.Trojan,
        EConfigType.Hysteria2,
        EConfigType.WireGuard,
        EConfigType.MASQUE,
        EConfigType.SOCKS,
        EConfigType.HTTP,
        EConfigType.TUIC,
        EConfigType.Anytls,
        EConfigType.Naive,
    ];

    /// <summary>The kinds of «Add» shown only with "Show settings for experts" on.</summary>
    public static IReadOnlyList<EConfigType> ExpertKinds { get; } =
    [
        EConfigType.Custom,
        EConfigType.Outbound,
        EConfigType.PolicyGroup,
        EConfigType.ProxyChain,
    ];

    /// <summary>
    /// «Sort by…»: the columns of v2rayN's server table a click on the header sorted by
    /// (ProfilesView, ConfigHandler.SortServers), with their names. Traffic only while statistics
    /// are on and the IP information only when its test is set up, as the columns were shown.
    /// </summary>
    public static List<(EServerColName Column, string Label)> SortColumns(bool statistics, bool ipInfo)
    {
        var columns = new List<(EServerColName Column, string Label)>
        {
            (EServerColName.Remarks, ResUI.LvRemarks),
            (EServerColName.ConfigType, ResUI.SvoRayServerProtocol),
            (EServerColName.Address, ResUI.LvAddress),
            (EServerColName.Port, ResUI.LvPort),
            (EServerColName.Network, ResUI.GbTransport),
            (EServerColName.StreamSecurity, ResUI.LvTLS),
            (EServerColName.SubRemarks, ResUI.SvoRayServerSource),
            (EServerColName.DelayVal, ResUI.SvoRayServerDelay),
            (EServerColName.SpeedVal, ResUI.SvoRayServerSpeed),
        };
        if (ipInfo)
        {
            columns.Add((EServerColName.IpInfo, ResUI.LvTestIpInfo));
        }
        if (statistics)
        {
            columns.Add((EServerColName.TodayUp, ResUI.LvTodayUploadDataAmount));
            columns.Add((EServerColName.TodayDown, ResUI.LvTodayDownloadDataAmount));
            columns.Add((EServerColName.TotalUp, ResUI.LvTotalUploadDataAmount));
            columns.Add((EServerColName.TotalDown, ResUI.LvTotalDownloadDataAmount));
        }
        return columns;
    }

    /// <summary>Where a server of this kind is edited.</summary>
    public static ESvoRayServerEditor EditorFor(EConfigType configType) => configType switch
    {
        EConfigType.Custom or EConfigType.Outbound => ESvoRayServerEditor.Custom,
        _ when configType.IsGroupType() => ESvoRayServerEditor.Group,
        _ => ESvoRayServerEditor.Standard,
    };

    /// <summary>The protocol as people write it.</summary>
    public static string ProtocolName(EConfigType configType) => configType switch
    {
        EConfigType.Anytls => "AnyTLS",
        EConfigType.Naive => "NaïveProxy",
        EConfigType.Custom => ResUI.SvoRayServerKindCustom,
        EConfigType.Outbound => ResUI.SvoRayServerKindOutbound,
        EConfigType.PolicyGroup => ResUI.TbConfigTypePolicyGroup,
        EConfigType.ProxyChain => ResUI.TbConfigTypeProxyChain,
        _ => configType.ToString(),
    };

    /// <summary>
    /// The chips over the list: «All», each subscription in the given order (the name the
    /// simple screen uses, its flag taken out), then the standalone servers when there are any.
    /// The "All" placeholder ProfilesViewModel puts first in its list (no id) is not a subscription.
    /// </summary>
    public static List<SvoRayServerChip> Chips(IEnumerable<SubItem> subs, bool hasStandalone, string allTitle, string standaloneTitle)
    {
        var chips = new List<SvoRayServerChip> { new(ESvoRayServerChipKind.All, null, allTitle, null) };
        foreach (var sub in subs.Where(sub => sub.Id.IsNotEmpty()))
        {
            var (flag, text) = SvoRayFlag.Split(SvoRaySubscriptionLabel.For(sub));
            chips.Add(new(ESvoRayServerChipKind.Subscription, sub.Id, text, flag));
        }
        if (hasStandalone)
        {
            chips.Add(new(ESvoRayServerChipKind.Standalone, null, standaloneTitle, null));
        }
        return chips;
    }

    /// <summary>
    /// The subscription v2rayN's list is narrowed to (Config.SubIndexId) for a chip: the
    /// subscription's id, or empty - every server - for «All» and for the standalone servers,
    /// which the page then narrows itself (<see cref="IsStandalone"/>).
    /// </summary>
    public static string SubIndexIdFor(SvoRayServerChip chip) =>
        chip.Kind == ESvoRayServerChipKind.Subscription ? chip.SubId ?? string.Empty : string.Empty;

    /// <summary>A server that belongs to none of the subscriptions there are.</summary>
    public static bool IsStandalone(ProfileItemModel profile, IReadOnlySet<string> subIds) =>
        profile.Subid.IsNullOrEmpty() || !subIds.Contains(profile.Subid);

    /// <summary>The name of a row without the flag emoji the row draws as a picture, and that flag.</summary>
    public static (string? FlagCode, string Name) NameOf(ProfileItemModel profile)
    {
        var (flag, text) = SvoRayFlag.Split(profile.GetDisplayName());
        return (flag, text);
    }

    /// <summary>
    /// The small line under a row's name: protocol, transport other than the default raw,
    /// TLS or Reality, and the subscription while all servers are listed together. Never the
    /// address, which the list keeps out of screenshots; the side panel shows it.
    /// </summary>
    public static string Subtitle(ProfileItemModel profile, string? sourceLabel)
    {
        var parts = new List<string> { ProtocolName(profile.ConfigType) };
        if (!profile.ConfigType.IsComplexType())
        {
            if (profile.Network.IsNotEmpty() && profile.Network != Global.DefaultNetwork)
            {
                parts.Add(profile.Network);
            }
            if (profile.StreamSecurity.IsNotEmpty())
            {
                parts.Add(profile.StreamSecurity == Global.StreamSecurityReality ? "Reality" : profile.StreamSecurity.ToUpperInvariant());
            }
        }
        if (sourceLabel.IsNotEmpty())
        {
            parts.Add(sourceLabel!);
        }
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// A delay as the row shows it: milliseconds by speed, "no answer" for a failed test, the
    /// test's own note while it runs, nothing when never tested.
    /// </summary>
    /// <param name="millisecondsFormat">"{0} ms".</param>
    public static (ESvoRayDelayLevel Level, string Text) Delay(int delay, string? delayVal, string millisecondsFormat, string failedText)
    {
        if (delay > 0)
        {
            var level = delay < FastDelay ? ESvoRayDelayLevel.Fast
                : delay < UsableDelay ? ESvoRayDelayLevel.Usable
                : ESvoRayDelayLevel.Slow;
            return (level, string.Format(millisecondsFormat, delay));
        }
        if (delay < 0 || delayVal?.Trim() == "-1")
        {
            return (ESvoRayDelayLevel.Failed, failedText);
        }
        return delayVal.IsNullOrEmpty() || delayVal == "0"
            ? (ESvoRayDelayLevel.None, string.Empty)
            : (ESvoRayDelayLevel.Message, delayVal!.Trim());
    }

    /// <summary>A measured speed in MB/s with its unit, or the test's note as it is.</summary>
    /// <param name="unitFormat">"{0} MB/s".</param>
    public static string Speed(string? speedVal, string unitFormat)
    {
        var value = speedVal?.Trim();
        if (value.IsNullOrEmpty())
        {
            return string.Empty;
        }
        return decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var speed) && speed > 0
            ? string.Format(unitFormat, speed.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture))
            : value!;
    }

    /// <summary>
    /// The lines of a server's side panel: what v2rayN's table had as columns. Traffic only
    /// while statistics are on, the IP information only when its test is set up, empty values left out.
    /// </summary>
    /// <param name="sourceLabel">The subscription's name as the chips show it; null for a standalone server.</param>
    public static List<(string Label, string Value)> Details(ProfileItemModel profile, string? sourceLabel, bool statistics, bool ipInfo)
    {
        var rows = new List<(string Label, string Value)>
        {
            (ResUI.SvoRayServerProtocol, ProtocolName(profile.ConfigType)),
        };
        if (!profile.ConfigType.IsComplexType())
        {
            rows.Add((ResUI.LvAddress, profile.Address ?? string.Empty));
            rows.Add((ResUI.LvPort, profile.Port > 0 ? profile.Port.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty));
            rows.Add((ResUI.GbTransport, profile.Network ?? string.Empty));
            rows.Add((ResUI.LvTLS, profile.StreamSecurity ?? string.Empty));
        }
        rows.Add((ResUI.SvoRayServerSource, sourceLabel.IsNotEmpty() ? sourceLabel! : ResUI.SvoRayStandaloneServers));
        if (ipInfo)
        {
            rows.Add((ResUI.LvTestIpInfo, profile.IpInfo ?? string.Empty));
        }
        if (statistics)
        {
            rows.Add((ResUI.LvTodayUploadDataAmount, profile.TodayUp ?? string.Empty));
            rows.Add((ResUI.LvTodayDownloadDataAmount, profile.TodayDown ?? string.Empty));
            rows.Add((ResUI.LvTotalUploadDataAmount, profile.TotalUp ?? string.Empty));
            rows.Add((ResUI.LvTotalDownloadDataAmount, profile.TotalDown ?? string.Empty));
        }
        return rows.Where(row => row.Value.IsNotEmpty()).ToList();
    }

    /// <summary>
    /// The v2rayN notices that report something that did not work. The Servers page shows the
    /// notices of the commands it runs in the window's status line, these ones in red.
    /// </summary>
    public static bool IsFailureNotice(string? message)
    {
        if (message.IsNullOrEmpty())
        {
            return false;
        }
        string[] failures =
        [
            ResUI.OperationFailed,
            ResUI.PleaseSelectServer,
            ResUI.PleaseFillRemarks,
            ResUI.FillServerAddress,
            ResUI.FillServerAddressCustom,
            ResUI.FillCorrectServerPort,
            ResUI.FillPassword,
            ResUI.FillUUID,
            ResUI.PleaseSelectEncryption,
            ResUI.InvalidHy2RealmUrl,
            ResUI.InvalidHttpOutboundHeaders,
            ResUI.NoValidQRcodeFound,
            ResUI.FailedImportedCustomServer,
            ResUI.FailedReadConfiguration,
        ];
        return failures.Contains(message);
    }
}
