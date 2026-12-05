namespace ServiceLib.Models.Entities;

[Serializable]
public class SubItem
{
    [PrimaryKey]
    public string Id { get; set; }

    public string Remarks { get; set; }

    public string Url { get; set; }

    public string MoreUrl { get; set; }

    public bool Enabled { get; set; } = true;

    public string UserAgent { get; set; } = string.Empty;

    public string? RequestHeaders { get; set; }

    public int Sort { get; set; }

    public string? Filter { get; set; }

    /// <summary>
    /// Minutes between automatic refreshes; 0 is never. A new subscription refreshes every
    /// few hours, so the server list and the provider's routing stay current without a click.
    /// </summary>
    public int AutoUpdateInterval { get; set; } = SvoRayAutoUpdate.SubscriptionIntervalMinutes;

    public long UpdateTime { get; set; }

    public string? ConvertTarget { get; set; }

    public string? PrevProfile { get; set; }

    public string? NextProfile { get; set; }

    public int? PreSocksPort { get; set; }

    public string? Memo { get; set; }

    public string? SupportUrl { get; set; }

    /// <summary>
    /// Routing profile from the server's <c>routing</c> header, validated and stored as JSON;
    /// null when the server sends none. See <see cref="SvoRayServerRouting"/>.
    /// </summary>
    public string? RoutingProfile { get; set; }

    /// <summary>
    /// Last <c>Subscription-Userinfo</c> the server sent, normalised; null when it sends none.
    /// See <see cref="SvoRaySubscriptionUsage"/>.
    /// </summary>
    public string? UsageInfo { get; set; }

    /// <summary>
    /// The provider's name from the <c>profile-title</c> header; null when it sends none.
    /// See <see cref="SvoRaySubscriptionLabel"/>.
    /// </summary>
    public string? ProfileTitle { get; set; }

    public ECoreType? CustomCoreType { get; set; }

    /// <summary>
    /// When a download of this subscription last brought servers (Unix seconds); 0 for never.
    /// Shown on the Subscriptions page only: the scheduler goes by <see cref="UpdateTime"/>,
    /// which it sets back after a failed attempt. See <see cref="SvoRaySubscriptionRefresh"/>.
    /// </summary>
    public long LastSuccessTime { get; set; }

    /// <summary>Refreshes in a row that brought no usable list; 0 after a success. See <see cref="SvoRaySubscriptionRefresh"/>.</summary>
    public int FailedRefreshCount { get; set; }

    /// <summary>
    /// "Automatically the fastest server": while a server of this subscription is in use, SvoRay
    /// measures all of them now and then and moves to a clearly faster one by itself. Turned off
    /// when the user picks one of its servers by hand. See <see cref="SvoRayAutoServer"/>.
    /// </summary>
    public bool AutoFastest { get; set; }
}
