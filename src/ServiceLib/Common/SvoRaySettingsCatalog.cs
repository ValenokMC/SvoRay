namespace ServiceLib.Common;

/// <summary>Who a setting is shown to.</summary>
public enum ESvoRaySettingLevel
{
    /// <summary>Shown to everyone.</summary>
    Basic,

    /// <summary>Shown only with "Show settings for experts" switched on.</summary>
    Expert
}

/// <summary>One config setting a SvoRay page shows.</summary>
/// <param name="Key">"Item.Property" of <see cref="Config"/>, made with <see cref="SvoRaySettingsCatalog.KeyOf"/>.</param>
/// <param name="Level">Basic or for experts.</param>
/// <param name="SetBySvoRay">
/// SvoRay writes this value itself on every connect (SvoRayService.PrepareAsync in the WPF app),
/// so an edit would be lost without a word. Such a setting is shown read-only, marked
/// "set by SvoRay", never as an editable field.
/// </param>
/// <param name="ReloadsCore">
/// The core reads the value when it starts, so a saved change reloads a running connection, as
/// v2rayN's settings windows do after saving. False for what only the app itself reads.
/// </param>
public sealed record SvoRaySetting(string Key, ESvoRaySettingLevel Level, bool SetBySvoRay = false, bool ReloadsCore = true)
{
    public bool IsVisible(bool showExpert) => Level == ESvoRaySettingLevel.Basic || showExpert;

    public bool IsEditable => !SetBySvoRay;
}

/// <summary>
/// The one place that says, for each setting a SvoRay page shows, whether it is basic or for
/// experts and whether SvoRay overwrites it on connect. Pages ask this catalog rather than
/// deciding for themselves, so no page can show as editable a field the next connect rewrites.
/// </summary>
/// <remarks>
/// Adding a setting to a page: add it here first (with <see cref="KeyOf"/> and nameof, so a
/// rename in the config breaks the build, not the page), then look it up by the same key.
/// Looking up a key that is not here throws: an unlisted setting is a mistake to fix, not a
/// default to guess. The tests check that every key names a real config property, and they read
/// PrepareAsync's source to check that the fields it assigns are exactly <see cref="WrittenOnConnect"/>.
/// </remarks>
public static class SvoRaySettingsCatalog
{
    public static string KeyOf(string item, string property) => $"{item}.{property}";

    /// <summary>
    /// Fields SvoRayService.PrepareAsync writes on every connect. Kept as a list of its own so the
    /// tests can hold it against the catalog; when PrepareAsync starts writing a new field, add it here.
    /// </summary>
    public static IReadOnlyList<string> WrittenOnConnect { get; } =
    [
        KeyOf(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.DirectDNS)),
        KeyOf(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.RemoteDNS)),
        KeyOf(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.BootstrapDNS)),
        KeyOf(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.BindInterface)),
        KeyOf(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.SendThrough)),
        KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.AutoRoute)),
        KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.StrictRoute)),
        KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.EnableLegacyProtect)),
        KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.EnableIPv6Address)),
        KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.Stack)),
        KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.Mtu)),
        KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.RouteExcludeAddress)),
    ];

    private static readonly SvoRaySetting[] Settings =
    [
        // DNS: the three servers are rewritten on connect, shown read-only in the basic group.
        SetBySvoRay(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.DirectDNS), ESvoRaySettingLevel.Basic),
        SetBySvoRay(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.RemoteDNS), ESvoRaySettingLevel.Basic),
        SetBySvoRay(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.BootstrapDNS), ESvoRaySettingLevel.Basic),
        Basic(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.UseSystemHosts)),
        Basic(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.BlockAAAAQuery)),
        Basic(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.Hosts)),

        // TUN: an expert group; most of it SvoRay sets itself for each connect.
        SetBySvoRay(nameof(Config.TunModeItem), nameof(TunModeItem.AutoRoute), ESvoRaySettingLevel.Expert),
        SetBySvoRay(nameof(Config.TunModeItem), nameof(TunModeItem.StrictRoute), ESvoRaySettingLevel.Expert),
        SetBySvoRay(nameof(Config.TunModeItem), nameof(TunModeItem.EnableLegacyProtect), ESvoRaySettingLevel.Expert),
        SetBySvoRay(nameof(Config.TunModeItem), nameof(TunModeItem.EnableIPv6Address), ESvoRaySettingLevel.Expert),
        SetBySvoRay(nameof(Config.TunModeItem), nameof(TunModeItem.Stack), ESvoRaySettingLevel.Expert),
        SetBySvoRay(nameof(Config.TunModeItem), nameof(TunModeItem.Mtu), ESvoRaySettingLevel.Expert),
        SetBySvoRay(nameof(Config.TunModeItem), nameof(TunModeItem.RouteExcludeAddress), ESvoRaySettingLevel.Expert),
        Expert(nameof(Config.TunModeItem), nameof(TunModeItem.IcmpRouting)),
        Expert(nameof(Config.TunModeItem), nameof(TunModeItem.IPv4Address)),
        Expert(nameof(Config.TunModeItem), nameof(TunModeItem.IPv6Address)),

        // The adapter the core binds to in TUN; cleared again in proxy mode.
        SetBySvoRay(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.BindInterface), ESvoRaySettingLevel.Expert),
        SetBySvoRay(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.SendThrough), ESvoRaySettingLevel.Expert),

        // Bypassing blocks.
        Basic(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.EnableFragment)),
        Basic(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.DefFingerprint)),
        Expert(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.EnableFinalFragment)),
        Expert(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.DefUserAgent)),
        Expert(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Packets)),
        // Lengths and Delays, not the old Length and Interval: those are read only to migrate an old config.
        Expert(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Lengths)),
        Expert(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Delays)),
        Expert(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.MaxSplit)),

        // Routing: the user's own choices, then v2rayN's domain strategies for experts. The rule
        // set SvoRay builds from the choices is DB state (SvoRayRoutingSets), not a key here.
        Basic(nameof(Config.SvoRayItem), nameof(SvoRayItem.UseServerRouting)),
        Basic(nameof(Config.SvoRayItem), nameof(SvoRayItem.BypassTorrents)),
        Basic(nameof(Config.SvoRayItem), nameof(SvoRayItem.RoutingMode)),
        Basic(nameof(Config.SvoRayItem), nameof(SvoRayItem.RuleDomains)),
        Basic(nameof(Config.SvoRayItem), nameof(SvoRayItem.CustomGameFolders)),
        Expert(nameof(Config.RoutingBasicItem), nameof(RoutingBasicItem.DomainStrategy)),
        Expert(nameof(Config.RoutingBasicItem), nameof(RoutingBasicItem.DomainStrategy4Singbox)),

        // Proxy mode and LAN access.
        Basic(nameof(Config.Inbound), nameof(InItem.LocalPort)),
        Basic(nameof(Config.Inbound), nameof(InItem.AllowLANConn)),
        Expert(nameof(Config.Inbound), nameof(InItem.SecondLocalPortEnabled)),
        Expert(nameof(Config.Inbound), nameof(InItem.UdpEnabled)),
        Expert(nameof(Config.Inbound), nameof(InItem.SniffingEnabled)),
        Expert(nameof(Config.Inbound), nameof(InItem.RouteOnly)),

        // ----- Network and Bypass pages (stage 5): the rest of their settings -----
        // Not listed, on purpose: the kill switch (SvoRayItem.KillSwitch) is switched at once by the
        // home screen's handler, which also puts the filters up or down; the custom DNS of Xray and
        // sing-box are DNSItem rows in the database, not config fields (SvoRayCustomDnsEdit).
        // Its allowance of SSH at the server's address is read by the kill switch's own 2-second
        // refresh (SvoRayKillSwitch.ServerSsh), not by the core.
        Expert(nameof(Config.SvoRayItem), nameof(SvoRayItem.KillSwitchServerSsh), reloadsCore: false),
        // Proxy mode: the system proxy is set again by the reload, so these reload too.
        Basic(nameof(Config.SystemProxyItem), nameof(SystemProxyItem.NotProxyLocalAddress)),
        Basic(nameof(Config.SystemProxyItem), nameof(SystemProxyItem.SystemProxyExceptions)),
        Expert(nameof(Config.SystemProxyItem), nameof(SystemProxyItem.CustomSystemProxyPacPath)),
        Expert(nameof(Config.SystemProxyItem), nameof(SystemProxyItem.SystemProxyAdvancedProtocol)),
        // LAN access: a port of its own with a login.
        Basic(nameof(Config.Inbound), nameof(InItem.NewPort4LAN)),
        Basic(nameof(Config.Inbound), nameof(InItem.User)),
        Basic(nameof(Config.Inbound), nameof(InItem.Pass)),
        Expert(nameof(Config.Inbound), nameof(InItem.DestOverride)),
        // DNS for experts (the three servers above are SvoRay's).
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.Strategy4Freedom)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.Strategy4Proxy)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.Strategy4ProxyDial)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.ParallelQuery)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.ServeStale)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.EnableHappyEyeballs)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.FakeIP)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.FakeIPRange)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.BlockBindingQuery)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.DirectExpectedIPs)),
        Expert(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.AddCommonHosts)),
        // Bypassing blocks for experts: Mux, Hysteria's bandwidth.
        Expert(nameof(Config.Mux4RayItem), nameof(Mux4RayItem.Concurrency)),
        Expert(nameof(Config.Mux4RayItem), nameof(Mux4RayItem.XudpConcurrency)),
        Expert(nameof(Config.Mux4RayItem), nameof(Mux4RayItem.XudpProxyUDP443)),
        Expert(nameof(Config.Mux4SboxItem), nameof(Mux4SboxItem.Protocol)),
        Expert(nameof(Config.HysteriaItem), nameof(HysteriaItem.UpMbps)),
        Expert(nameof(Config.HysteriaItem), nameof(HysteriaItem.DownMbps)),
        // FreeTurn over its links (SvoRayFreeTurnOptions); the reload restarts the client with them.
        Expert(nameof(Config.SvoRayItem), nameof(SvoRayItem.FreeTurnStreams)),
        Expert(nameof(Config.SvoRayItem), nameof(SvoRayItem.FreeTurnStreamsPerCred)),
        Expert(nameof(Config.SvoRayItem), nameof(SvoRayItem.FreeTurnTransport)),
        // The core's log and sing-box's cache file (Network, "Core: log and cache", for experts).
        Expert(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.LogEnabled)),
        Expert(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.Loglevel)),
        Expert(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.EnableCacheFile4Sbox)),
        // ----- end of the Network and Bypass block -----

        // App: read by the app, not the core. Autostart is not listed on purpose: switching it also
        // registers or removes the logon task (MainWindow's toggle), which a plain write would skip.
        Basic(nameof(Config.SvoRayItem), nameof(SvoRayItem.ShowExpertSettings), reloadsCore: false),
        Expert(nameof(Config.GuiItem), nameof(GUIItem.EnableHWA), reloadsCore: false),

        // App page (AppSettingsPage). Theme, accent, font size and language are not here: they
        // apply at once through v2rayN's ThemeSettingViewModel and the home screen's language
        // code, as before. Core per protocol (a list) and hotkeys have edits of their own
        // (SvoRayCoreTypeEdit, SvoRayHotkeys); the full config templates live in the database.
        Basic(nameof(Config.UiItem), nameof(UIItem.AutoHideStartup), reloadsCore: false),
        Basic(nameof(Config.GuiItem), nameof(GUIItem.AutoUpdateInterval), reloadsCore: false),
        // "Automatic updates": read by the window's update timer (SvoRayAutoInstall).
        Basic(nameof(Config.SvoRayItem), nameof(SvoRayItem.AutoInstallUpdates), reloadsCore: false),
        Expert(nameof(Config.UiItem), nameof(UIItem.CurrentFontFamily), reloadsCore: false),
        Expert(nameof(Config.ConstItem), nameof(ConstItem.GeoSourceUrl), reloadsCore: false),
        // The sing-box config names its rule sets by this address.
        Expert(nameof(Config.ConstItem), nameof(ConstItem.SrsSourceUrl)),
        Expert(nameof(Config.ConstItem), nameof(ConstItem.RouteRulesTemplateSourceUrl), reloadsCore: false),
        Expert(nameof(Config.GuiItem), nameof(GUIItem.RootCertProvider), reloadsCore: false),
        Expert(nameof(Config.WebDavItem), nameof(WebDavItem.Url), reloadsCore: false),
        Expert(nameof(Config.WebDavItem), nameof(WebDavItem.UserName), reloadsCore: false),
        Expert(nameof(Config.WebDavItem), nameof(WebDavItem.Password), reloadsCore: false),
        Expert(nameof(Config.WebDavItem), nameof(WebDavItem.DirName), reloadsCore: false),
        // Xray's balancer probes servers at the delay test address.
        Expert(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedPingTestUrl)),
        Expert(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedTestUrl), reloadsCore: false),
        Expert(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.UdpTestTarget), reloadsCore: false),
        Expert(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.IPAPIUrl), reloadsCore: false),
        Expert(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedTestTimeout), reloadsCore: false),
        Expert(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.MixedConcurrencyCount), reloadsCore: false),
        // Traffic statistics are part of the core's config (its stats API).
        Expert(nameof(Config.GuiItem), nameof(GUIItem.EnableStatistics)),
        Expert(nameof(Config.GuiItem), nameof(GUIItem.DisplayRealTimeSpeed)),
        Expert(nameof(Config.GuiItem), nameof(GUIItem.TrayMenuServersLimit), reloadsCore: false),
        Expert(nameof(Config.UiItem), nameof(UIItem.DoubleClick2Activate), reloadsCore: false),
        Expert(nameof(Config.UiItem), nameof(UIItem.EnableDragDropSort), reloadsCore: false),
        Expert(nameof(Config.GuiItem), nameof(GUIItem.KeepOlderDedupl), reloadsCore: false),
    ];

    private static readonly Dictionary<string, SvoRaySetting> ByKey =
        Settings.ToDictionary(setting => setting.Key, StringComparer.Ordinal);

    public static IReadOnlyList<SvoRaySetting> All => Settings;

    /// <summary>The setting under a key; throws for a key the catalog does not list.</summary>
    public static SvoRaySetting Get(string key)
        => ByKey.TryGetValue(key, out var setting)
            ? setting
            : throw new KeyNotFoundException($"'{key}' is not in SvoRaySettingsCatalog; add it there before a page shows it.");

    public static SvoRaySetting Get(string item, string property) => Get(KeyOf(item, property));

    public static bool TryGet(string key, out SvoRaySetting setting)
        => ByKey.TryGetValue(key, out setting!);

    /// <summary>Whether a page shows the setting, given the "for experts" switch.</summary>
    public static bool IsVisible(string key, bool showExpert) => Get(key).IsVisible(showExpert);

    /// <summary>Whether a page must show the setting read-only ("set by SvoRay").</summary>
    public static bool IsReadOnly(string key) => Get(key).SetBySvoRay;

    private static SvoRaySetting Basic(string item, string property, bool reloadsCore = true)
        => new(KeyOf(item, property), ESvoRaySettingLevel.Basic, ReloadsCore: reloadsCore);

    private static SvoRaySetting Expert(string item, string property, bool reloadsCore = true)
        => new(KeyOf(item, property), ESvoRaySettingLevel.Expert, ReloadsCore: reloadsCore);

    private static SvoRaySetting SetBySvoRay(string item, string property, ESvoRaySettingLevel level)
        => new(KeyOf(item, property), level, SetBySvoRay: true);
}
