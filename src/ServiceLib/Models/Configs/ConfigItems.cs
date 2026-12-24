namespace ServiceLib.Models.Configs;

[Serializable]
public class CoreBasicItem
{
    public bool LogEnabled { get; set; }

    public string Loglevel { get; set; }

    public string DefFingerprint { get; set; }

    public string DefUserAgent { get; set; }

    public string? SendThrough { get; set; }

    public string? BindInterface { get; set; }

    public bool EnableFragment { get; set; }

    public bool EnableFinalFragment { get; set; }

    public bool EnableCacheFile4Sbox { get; set; } = true;
}

[Serializable]
public class InItem
{
    public int LocalPort { get; set; }
    public string Protocol { get; set; }
    public bool UdpEnabled { get; set; }
    public bool SniffingEnabled { get; set; } = true;
    public List<string>? DestOverride { get; set; } = ["http", "tls"];
    public bool RouteOnly { get; set; }
    public bool AllowLANConn { get; set; }
    public bool NewPort4LAN { get; set; }
    public string User { get; set; }
    public string Pass { get; set; }
    public bool SecondLocalPortEnabled { get; set; }
}

[Serializable]
public class KcpItem
{
    public int Mtu { get; set; }

    public int Tti { get; set; }

    public int UplinkCapacity { get; set; }

    public int DownlinkCapacity { get; set; }

    public int CwndMultiplier { get; set; }

    public int MaxSendingWindow { get; set; }
}

[Serializable]
public class GrpcItem
{
    public int? IdleTimeout { get; set; }
    public int? HealthCheckTimeout { get; set; }
    public bool? PermitWithoutStream { get; set; }
    public int? InitialWindowsSize { get; set; }
}

[Serializable]
public class GUIItem
{
    public bool AutoRun { get; set; }
    public bool EnableStatistics { get; set; }
    public bool DisplayRealTimeSpeed { get; set; }
    public bool KeepOlderDedupl { get; set; }
    public int AutoUpdateInterval { get; set; }
    public int TrayMenuServersLimit { get; set; } = 20;
    // SvoRay draws on the GPU by default: software rendering is what made its window stutter.
    // WPF still falls back to software by itself where no GPU is usable (remote desktop, VMs).
    public bool EnableHWA { get; set; } = true;
    public bool EnableLog { get; set; } = true;
    public string? RootCertProvider { get; set; }
}

[Serializable]
public class MsgUIItem
{
    public string? MainMsgFilter { get; set; }
    public bool? AutoRefresh { get; set; }
}

[Serializable]
public class UIItem
{
    public bool EnableAutoAdjustMainLvColWidth { get; set; }
    public int MainGirdHeight1 { get; set; }
    public int MainGirdHeight2 { get; set; }
    public EGirdOrientation MainGirdOrientation { get; set; } = EGirdOrientation.Vertical;
    public string? ColorPrimaryName { get; set; }
    public string? CurrentTheme { get; set; }
    public string CurrentLanguage { get; set; }
    public string CurrentFontFamily { get; set; }
    public int CurrentFontSize { get; set; }
    public bool EnableDragDropSort { get; set; }
    public bool DoubleClick2Activate { get; set; }
    public bool AutoHideStartup { get; set; }
    public bool Hide2TrayWhenClose { get; set; }
    public bool MacOSShowInDock { get; set; }
    public List<ColumnItem> MainColumnItem { get; set; }
    public List<WindowSizeItem> WindowSizeItem { get; set; }
    public bool HideColumnIpInfo { get; set; }
}

[Serializable]
public class ConstItem
{
    public string? SubConvertUrl { get; set; }
    public string? GeoSourceUrl { get; set; }
    public string? SrsSourceUrl { get; set; }
    public string? RouteRulesTemplateSourceUrl { get; set; }
}

[Serializable]
public class KeyEventItem
{
    public EGlobalHotkey EGlobalHotkey { get; set; }

    public bool Alt { get; set; }

    public bool Control { get; set; }

    public bool Shift { get; set; }

    public int? KeyCode { get; set; }
}

[Serializable]
public class CoreTypeItem
{
    public EConfigType ConfigType { get; set; }

    public ECoreType CoreType { get; set; }
}

[Serializable]
public class TunModeItem
{
    public bool EnableTun { get; set; }
    public bool AutoRoute { get; set; } = true;
    public bool StrictRoute { get; set; } = true;
    public string Stack { get; set; }
    public int Mtu { get; set; }
    public bool EnableIPv6Address { get; set; }
    public string IcmpRouting { get; set; }
    public bool EnableLegacyProtect { get; set; } = true;
    public List<string>? RouteExcludeAddress { get; set; }
    public string IPv4Address { get; set; }
    public string IPv6Address { get; set; }
}

[Serializable]
public class SpeedTestItem
{
    public int SpeedTestTimeout { get; set; }
    public string SpeedTestUrl { get; set; }
    public string SpeedPingTestUrl { get; set; }
    public int MixedConcurrencyCount { get; set; }
    public string IPAPIUrl { get; set; }
    public string UdpTestTarget { get; set; }
    public int? SpeedTestPageSize { get; set; }
    public int? SpeedTestDelayInterval { get; set; }
}

[Serializable]
public class RoutingBasicItem
{
    public string DomainStrategy { get; set; }
    public string DomainStrategy4Singbox { get; set; }
    public string RoutingIndexId { get; set; }
}

[Serializable]
public class ColumnItem
{
    public string Name { get; set; }
    public int Width { get; set; }
    public int Index { get; set; }
}

[Serializable]
public class Mux4RayItem
{
    public int? Concurrency { get; set; }
    public int? XudpConcurrency { get; set; }
    public string? XudpProxyUDP443 { get; set; }
}

[Serializable]
public class Mux4SboxItem
{
    public string Protocol { get; set; }
    public int MaxConnections { get; set; }
    public bool? Padding { get; set; }
}

[Serializable]
public class HysteriaItem
{
    public int UpMbps { get; set; }
    public int DownMbps { get; set; }
    public int HopInterval { get; set; } = Global.Hysteria2DefaultHopInt;
}

[Serializable]
public class ClashUIItem
{
    public bool EnableIPv6 { get; set; }
    public bool EnableMixinContent { get; set; }
    public int ProxiesSorting { get; set; }
    public bool ProxiesAutoRefresh { get; set; }
    public int ProxiesRefreshInterval { get; set; } = 2;
    public bool ConnectionsAutoRefresh { get; set; }
    public int ConnectionsRefreshInterval { get; set; } = 2;
    public List<ColumnItem> ConnectionsColumnItem { get; set; }
}

[Serializable]
public class SystemProxyItem
{
    public ESysProxyType SysProxyType { get; set; }
    public string SystemProxyExceptions { get; set; }
    public bool NotProxyLocalAddress { get; set; } = true;
    public string SystemProxyAdvancedProtocol { get; set; }
    public string? CustomSystemProxyPacPath { get; set; }
    public string? CustomSystemProxyScriptPath { get; set; }
}

[Serializable]
public class WebDavItem
{
    public string? Url { get; set; }
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string? DirName { get; set; }
}

[Serializable]
public class CheckUpdateItem
{
    public bool UpdateViaProxy { get; set; } = true;
    public List<string>? SelectedCoreTypes { get; set; }
    public List<string>? CheckPreReleaseCoreTypes { get; set; }
}

[Serializable]
public class Fragment4RayItem
{
    public string? Packets { get; set; }
    public List<string>? Lengths { get; set; }
    public List<string>? Delays { get; set; }
    public string? MaxSplit { get; set; }

    // For migration from old version, remove those properties in the future
    public string? Length { get; set; }

    public string? Interval { get; set; }
    // migration end
}

[Serializable]
public class WindowSizeItem
{
    public string TypeName { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

[Serializable]
public class SimpleDNSItem
{
    public bool? UseSystemHosts { get; set; }
    public bool? AddCommonHosts { get; set; }
    public bool? FakeIP { get; set; }
    public bool? GlobalFakeIp { get; set; }
    public string? FakeIPRange { get; set; }
    public bool? BlockBindingQuery { get; set; }
    public bool? BlockAAAAQuery { get; set; }
    public string? DirectDNS { get; set; }
    public string? RemoteDNS { get; set; }
    public string? BootstrapDNS { get; set; }
    public string? Strategy4Freedom { get; set; }
    public string? Strategy4Proxy { get; set; }
    public string? Strategy4ProxyDial { get; set; }
    public bool? ServeStale { get; set; }
    public bool? ParallelQuery { get; set; }
    public string? Hosts { get; set; }
    public string? DirectExpectedIPs { get; set; }
    public bool? EnableHappyEyeballs { get; set; }
}

[Serializable]
public class HappyEyeballs4RayItem
{
    public int? TryDelayMs { get; set; }
    public bool? PrioritizeIPv6 { get; set; }
    public int? Interleave { get; set; }
    public int? MaxConcurrentTry { get; set; }
}

/// <summary>
/// Everything the simple screen owns. The advanced v2rayN settings stay untouched;
/// simple mode derives what it needs from here whenever a connection is prepared.
/// </summary>
[Serializable]
public class SvoRayItem
{
    public ESvoRayMode Mode { get; set; } = ESvoRayMode.Tun;

    public ESvoRayRoutingMode RoutingMode { get; set; } = ESvoRayRoutingMode.BypassListed;

    /// <summary>
    /// Bare host names, without a scheme or a matcher prefix - what the user typed, normalised.
    /// The routing profile is rebuilt from this list, never edited in place.
    /// </summary>
    public List<string> RuleDomains { get; set; } = [];

    /// <summary>Id of the routing profile simple mode generates, so it is reused instead of duplicated.</summary>
    public string? RoutingId { get; set; }

    /// <summary>
    /// Apply the routing profile the subscription sends (the same one Happ and INCY get), so a PC
    /// keeps Russian sites and game stores direct like the phone does.
    /// </summary>
    public bool UseServerRouting { get; set; } = true;

    public bool BypassTorrents { get; set; } = true;

    /// <summary>
    /// Game mode: everything started from a game library or launcher folder goes direct, while
    /// Discord, the browser and the rest stay on the VPN. Off until the user switches it on.
    /// </summary>
    public bool GameMode { get; set; }

    /// <summary>
    /// Set once hardware rendering has been switched on for a config written by an earlier
    /// build, which stored v2rayN's software-only default. Later choices in the advanced
    /// settings are left alone.
    /// </summary>
    public bool HardwareRenderingMigrated { get; set; }

    /// <summary>
    /// Set once a config written by an earlier build has been switched to TUN, the 0.5.0 default.
    /// After that the user's choice of mode is kept as is.
    /// </summary>
    public bool TunDefaultMigrated { get; set; }

    /// <summary>
    /// Set once the Hysteria2 bandwidth of a config written by an earlier build has been moved off
    /// v2rayN's 100/100 Mbps default, which forced Brutal at that speed, to none (BBR).
    /// A speed the user sets afterwards is kept.
    /// </summary>
    public bool HysteriaBbrMigrated { get; set; }

    /// <summary>
    /// Set once an empty default TLS fingerprint of a config written by an earlier build has been
    /// filled with "chrome". A fingerprint the user picks afterwards, empty included, is kept.
    /// </summary>
    public bool DefFingerprintMigrated { get; set; }

    /// <summary>
    /// Set once the home screen has offered the "RU set" (Russian domains go direct) to a user with
    /// an empty routing list, whatever the answer: it is asked once.
    /// </summary>
    public bool RussiaSetOffered { get; set; }

    /// <summary>
    /// Set once the subscriptions of a config written by an earlier build, all at v2rayN's
    /// "never", have been moved to a refresh every few hours. See <see cref="SvoRayAutoUpdate"/>.
    /// An interval the user sets afterwards, 0 included, is kept.
    /// </summary>
    public bool SubscriptionAutoUpdateMigrated { get; set; }

    /// <summary>
    /// LAN access of a config written by an earlier build was moved to a port of its own with a
    /// generated password (<see cref="SvoRayLanAccess.EnsureCredentials"/>); the window tells the
    /// user once, with the new port and password, then clears it.
    /// </summary>
    public bool LanAccessNoticePending { get; set; }

    /// <summary>
    /// Unix time of the last update of v2rayN's geo files by the scheduler, for its interval
    /// in the advanced settings; 0 when it never ran.
    /// </summary>
    public long LastGeoUpdate { get; set; }

    /// <summary>
    /// Folders the user added to game mode by hand, for games no launcher reports. Checked again
    /// at every connect, so a folder that was removed or turned into something too broad is skipped.
    /// </summary>
    public List<string> CustomGameFolders { get; set; } = [];

    /// <summary>Unix time of the last look at SvoRay's latest release, for the daily check.</summary>
    public long LastUpdateCheck { get; set; }

    /// <summary>
    /// The newer release that check found, so the footer keeps offering it after a restart until
    /// the next check; null when the running build was the latest.
    /// </summary>
    public string? AvailableUpdateVersion { get; set; }

    /// <summary>
    /// The release an automatic check last offered in a window or a notification, and when, so
    /// "Later" is not answered by the same question at the next check.
    /// </summary>
    public string? UpdateOfferedVersion { get; set; }

    public long UpdateOfferedAt { get; set; }

    /// <summary>
    /// "Automatic updates": an update offered and still not installed a week after it was first
    /// offered is installed by SvoRay itself at a safe moment (<see cref="SvoRayAutoInstall"/>). On
    /// by default, for a config written by an earlier build too (a missing field keeps this value).
    /// Off means updates install only with a click.
    /// </summary>
    public bool AutoInstallUpdates { get; set; } = true;

    /// <summary>
    /// The earliest offered release still not installed, and when it was first offered: the week
    /// of <see cref="SvoRayAutoInstall"/> counts from here. "Later" and newer releases found
    /// meanwhile leave it as it is.
    /// </summary>
    public string? UpdateFirstOfferedVersion { get; set; }

    public long UpdateFirstOfferedAt { get; set; }

    /// <summary>The release the automatic install last tried, and how many times (<see cref="SvoRayAutoInstall.MaxAttempts"/>).</summary>
    public string? AutoInstallAttemptVersion { get; set; }

    public int AutoInstallAttempts { get; set; }

    /// <summary>Left for the next start while the installer runs (<see cref="SvoRayUpdateRelaunch"/>); null otherwise.</summary>
    public SvoRayUpdateRelaunchMarker? UpdateRelaunch { get; set; }

    /// <summary>
    /// The adapter whose IPv4 forwarding SvoRay turned off for TUN and has to turn back on;
    /// null when it changed nothing. See <see cref="SvoRayForwarding"/>.
    /// </summary>
    public int? SuspendedForwardingInterface { get; set; }

    /// <summary>
    /// Kill switch: from the moment the user connects until they disconnect, nothing reaches the
    /// internet except through the VPN - not while it connects, not after it drops. Off until the
    /// user switches it on. See <see cref="SvoRayKillSwitch"/>.
    /// </summary>
    public bool KillSwitch { get; set; }

    /// <summary>
    /// For experts: with the kill switch on, other programs may also reach the VPN server's address
    /// over SSH (TCP 22), not only on the server's own port and the web ports - to manage one's own
    /// server. Off by default: SSH to the server goes past the tunnel, in the open, and shows
    /// whoever watches the line that the address also runs SSH.
    /// </summary>
    public bool KillSwitchServerSsh { get; set; }

    /// <summary>
    /// "Show settings for experts": off by default, so the pages show only what an ordinary user
    /// needs. Which setting is basic and which is for experts is in <see cref="SvoRaySettingsCatalog"/>.
    /// </summary>
    public bool ShowExpertSettings { get; set; }

    /// <summary>
    /// FreeTurn, for experts: parallel streams through the VK relay (the client's -n); 0 keeps
    /// what the link says, or the client's own default. See <see cref="SvoRayFreeTurnOptions"/>.
    /// </summary>
    public int FreeTurnStreams { get; set; }

    /// <summary>FreeTurn, for experts: streams per set of VK credentials (-streams-per-cred); 0 keeps the link's.</summary>
    public int FreeTurnStreamsPerCred { get; set; }

    /// <summary>FreeTurn, for experts: "udp" or "tcp" to the VK relay (-transport); empty keeps the link's.</summary>
    public string? FreeTurnTransport { get; set; }
}
