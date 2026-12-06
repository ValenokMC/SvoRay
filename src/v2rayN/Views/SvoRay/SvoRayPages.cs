using MaterialDesignThemes.Wpf;

namespace v2rayN.Views.SvoRay;

/// <summary>The sections of the window, in no particular order (the order is in <see cref="SvoRayPages"/>).</summary>
public enum SvoRayPageKey
{
    Home,
    Servers,
    Subscriptions,
    Routing,
    Network,
    Bypass,
    AppSettings,
    Log,
    Support,

    /// <summary>The old v2rayN interface, shown inside the page area until every section has its page.</summary>
    Classic
}

/// <summary>Where a section sits in the navigation.</summary>
public enum SvoRayNavPlacement
{
    Top,
    Bottom
}

/// <summary>One entry of the navigation.</summary>
/// <param name="Title">The full name: the tooltip and the name for screen readers.</param>
/// <param name="ShortTitle">The name under the icon in the rail.</param>
/// <param name="Create">
/// Makes the page on its first showing; null for the two sections MainWindow hosts itself (the
/// home screen and the classic v2rayN interface), whose controls its code still drives.
/// </param>
public sealed record SvoRayPageInfo(
    SvoRayPageKey Key,
    PackIconKind Icon,
    string Title,
    string ShortTitle,
    SvoRayNavPlacement Placement,
    Func<SvoRayPage>? Create);

/// <summary>
/// The navigation, top to bottom. The shell builds the navigation rail from this
/// list; a section is added or moved here and nowhere else.
/// </summary>
public static class SvoRayPages
{
    /// <summary>Built when the window is, so the titles come in the language the app runs in.</summary>
    public static IReadOnlyList<SvoRayPageInfo> Create() =>
    [
        new(SvoRayPageKey.Home, PackIconKind.HomeOutline, ResUI.SvoRayNavHome, ResUI.SvoRayNavShortHome, SvoRayNavPlacement.Top, null),
        new(SvoRayPageKey.Servers, PackIconKind.ServerNetwork, ResUI.SvoRayNavServers, ResUI.SvoRayNavShortServers, SvoRayNavPlacement.Top, () => new ServersPage()),
        new(SvoRayPageKey.Subscriptions, PackIconKind.Rss, ResUI.SvoRayNavSubscriptions, ResUI.SvoRayNavShortSubscriptions, SvoRayNavPlacement.Top, () => new SubscriptionsPage()),
        new(SvoRayPageKey.Routing, PackIconKind.SourceBranch, ResUI.SvoRayNavRouting, ResUI.SvoRayNavShortRouting, SvoRayNavPlacement.Top, () => new RoutingPage()),
        new(SvoRayPageKey.Network, PackIconKind.Lan, ResUI.SvoRayNavNetwork, ResUI.SvoRayNavShortNetwork, SvoRayNavPlacement.Top, () => new NetworkPage()),
        new(SvoRayPageKey.Bypass, PackIconKind.LockOpenVariantOutline, ResUI.SvoRayNavBypass, ResUI.SvoRayNavShortBypass, SvoRayNavPlacement.Top, () => new BypassPage()),
        new(SvoRayPageKey.AppSettings, PackIconKind.CogOutline, ResUI.SvoRayNavAppSettings, ResUI.SvoRayNavShortAppSettings, SvoRayNavPlacement.Top, () => new AppSettingsPage()),
        new(SvoRayPageKey.Log, PackIconKind.MessageTextOutline, ResUI.SvoRayNavLog, ResUI.SvoRayNavShortLog, SvoRayNavPlacement.Bottom, () => new LogPage()),
        new(SvoRayPageKey.Support, PackIconKind.HelpCircleOutline, ResUI.SvoRayNavSupport, ResUI.SvoRayNavShortSupport, SvoRayNavPlacement.Bottom, () => new SupportPage()),
        // Temporary: goes once stages 2-6 have moved every v2rayN feature into the pages above.
        new(SvoRayPageKey.Classic, PackIconKind.ViewDashboardOutline, ResUI.SvoRayNavClassic, ResUI.SvoRayNavShortClassic, SvoRayNavPlacement.Bottom, null),
    ];
}
