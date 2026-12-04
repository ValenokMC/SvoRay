namespace ServiceLib.Common;

/// <summary>
/// Where each field of a subscription (<see cref="SubItem"/>) lives on the Subscriptions page,
/// which replaces v2rayN's SubEditWindow. A subscription is a database row, not a config setting,
/// so it is listed here and not in <see cref="SvoRaySettingsCatalog"/>. The tests check that every
/// property of <see cref="SubItem"/> is in exactly one list, so a field the upstream sync brings
/// in cannot go missing from the page without a failing test.
/// </summary>
public static class SvoRaySubscriptionFields
{
    /// <summary>Shown to everyone in the subscription's editor.</summary>
    public static IReadOnlyList<string> Basic { get; } =
    [
        nameof(SubItem.Remarks),
        nameof(SubItem.Url),
        nameof(SubItem.AutoUpdateInterval),
    ];

    /// <summary>In the editor's "For experts" group.</summary>
    public static IReadOnlyList<string> Expert { get; } =
    [
        nameof(SubItem.Enabled),
        nameof(SubItem.MoreUrl),
        nameof(SubItem.Filter),
        nameof(SubItem.ConvertTarget),
        nameof(SubItem.UserAgent),
        nameof(SubItem.RequestHeaders),
        nameof(SubItem.Sort),
        nameof(SubItem.PrevProfile),
        nameof(SubItem.NextProfile),
        nameof(SubItem.CustomCoreType),
        nameof(SubItem.PreSocksPort),
        nameof(SubItem.Memo),
    ];

    /// <summary>
    /// Switched on the subscription's card (and by choosing its "Auto" row on the home screen),
    /// not in the editor.
    /// </summary>
    public static IReadOnlyList<string> OnCard { get; } =
    [
        nameof(SubItem.AutoFastest),
    ];

    /// <summary>
    /// Not edited by the user: the key, the scheduler's time and the time of the last download that
    /// brought servers (shown on the card), and what the provider sends with each download
    /// (support link, routing, traffic and expiry, title).
    /// </summary>
    public static IReadOnlyList<string> NotEditable { get; } =
    [
        nameof(SubItem.Id),
        nameof(SubItem.UpdateTime),
        nameof(SubItem.LastSuccessTime),
        nameof(SubItem.FailedRefreshCount),
        nameof(SubItem.SupportUrl),
        nameof(SubItem.RoutingProfile),
        nameof(SubItem.UsageInfo),
        nameof(SubItem.ProfileTitle),
    ];
}
