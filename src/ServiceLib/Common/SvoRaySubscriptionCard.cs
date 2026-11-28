namespace ServiceLib.Common;

/// <summary>How a subscription gets refreshed, as its card on the Subscriptions page says it.</summary>
public enum ESvoRaySubscriptionUpdate
{
    /// <summary>By itself every <see cref="SubItem.AutoUpdateInterval"/> minutes, and by hand.</summary>
    Automatic,

    /// <summary>Only by hand: the interval is 0.</summary>
    Manual,

    /// <summary>
    /// Not at all: v2rayN's "Enable update" is off, so even "Update" and "Update all" skip it
    /// (SubscriptionHandler.UpdateProcess).
    /// </summary>
    Off,

    /// <summary>A group without a link, holding servers added by hand: there is nothing to download.</summary>
    NoLink
}

/// <summary>
/// What the card of one subscription shows, worked out from the stored subscription: its name,
/// the traffic left and the expiry date from the same <c>Subscription-Userinfo</c> header the
/// home screen's usage line reads, when a download last brought servers and how it refreshes. The page
/// turns this into text; the rules (what is "low", what is "expired") live here and are tested.
/// </summary>
public sealed record SvoRaySubscriptionCard(
    string Title,
    int ServerCount,
    SvoRaySubscriptionUsage? Usage,
    DateTimeOffset? ExpiresAt,
    int? DaysLeft,
    DateTimeOffset? LastUpdated,
    ESvoRaySubscriptionUpdate Update,
    int IntervalMinutes)
{
    /// <summary>The share of the quota after which the traffic is shown as running out; the home screen uses the same.</summary>
    public const double LowTrafficShare = 0.9;

    /// <summary>An expiry this many days away or fewer is shown as close.</summary>
    public const int ExpirySoonDays = 3;

    /// <summary>The last second <see cref="DateTimeOffset"/> can hold; a larger expiry is noise, not a date.</summary>
    private const long MaxUnixSeconds = 253_402_300_799;

    /// <summary>Bytes left of the quota; null when the provider sends no limit.</summary>
    public long? RemainingBytes => Usage is { Total: > 0 } usage ? Math.Max(0, usage.Total - usage.Used) : null;

    public bool IsLowOnTraffic => Usage is { Total: > 0 } usage && usage.Used >= usage.Total * LowTrafficShare;

    public bool IsExpired => DaysLeft is <= 0;

    public bool ExpiresSoon => DaysLeft is > 0 and <= ExpirySoonDays;

    /// <summary>Whether "Update" can do anything for it; UpdateProcess skips the others.</summary>
    public bool CanUpdate => Update is ESvoRaySubscriptionUpdate.Automatic or ESvoRaySubscriptionUpdate.Manual;

    /// <param name="sub">The stored subscription.</param>
    /// <param name="serverCount">How many servers it brought.</param>
    /// <param name="now">The current time, for the days left.</param>
    public static SvoRaySubscriptionCard For(SubItem sub, int serverCount, DateTimeOffset now)
    {
        var usage = SvoRaySubscriptionUsage.Parse(sub.UsageInfo);
        var expiresAt = FromUnixSeconds(usage?.Expire ?? 0);
        int? daysLeft = expiresAt is { } expiry
            ? expiry <= now ? 0 : (int)Math.Ceiling((expiry - now).TotalDays)
            : null;

        // The same test as SubscriptionHandler's: only an http(s) link is downloaded.
        var url = sub.Url.TrimEx();
        var hasLink = url.StartsWith(Global.HttpsProtocol) || url.StartsWith(Global.HttpProtocol);
        var update = !hasLink ? ESvoRaySubscriptionUpdate.NoLink
            : !sub.Enabled ? ESvoRaySubscriptionUpdate.Off
            : sub.AutoUpdateInterval > 0 ? ESvoRaySubscriptionUpdate.Automatic : ESvoRaySubscriptionUpdate.Manual;

        return new SvoRaySubscriptionCard(
            SvoRaySubscriptionLabel.For(sub),
            Math.Max(0, serverCount),
            usage,
            expiresAt,
            daysLeft,
            // Not UpdateTime: the scheduler sets that back after a failure, and only it stamps it.
            FromUnixSeconds(sub.LastSuccessTime),
            update,
            Math.Max(0, sub.AutoUpdateInterval));
    }

    private static DateTimeOffset? FromUnixSeconds(long seconds)
    {
        return seconds is > 0 and <= MaxUnixSeconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
    }
}

/// <summary>
/// The choices of "How often" for a subscription's automatic update. v2rayN asks for minutes in
/// a free text field; the page offers hours, and keeps any other value an earlier build or the
/// classic interface stored so that opening the editor never changes it.
/// </summary>
public static class SvoRaySubscriptionInterval
{
    public static IReadOnlyList<int> Presets { get; } = [60, 3 * 60, SvoRayAutoUpdate.SubscriptionIntervalMinutes, 12 * 60, 24 * 60];

    /// <summary>The presets, plus <paramref name="current"/> in its place when it is none of them.</summary>
    public static IReadOnlyList<int> Choices(int current)
    {
        return current <= 0 || Presets.Contains(current)
            ? Presets
            : Presets.Append(current).Order().ToList();
    }

    /// <summary>
    /// The interval when the user turns the automatic update back on: the one it had, or the
    /// default for a subscription that was at "never".
    /// </summary>
    public static int WhenTurnedOn(int previous)
    {
        return previous > 0 ? previous : SvoRayAutoUpdate.SubscriptionIntervalMinutes;
    }

    /// <summary>Whole hours are shown as hours, anything else as minutes.</summary>
    public static bool IsWholeHours(int minutes) => minutes > 0 && minutes % 60 == 0;
}
