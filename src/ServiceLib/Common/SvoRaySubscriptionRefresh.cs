namespace ServiceLib.Common;

/// <summary>
/// Records how a subscription's refreshes go: when a download last brought servers (for the
/// "Updated …" line of its card) and how many in a row brought none (for the "not updating"
/// notice). Called by SubscriptionHandler.UpdateProcess for every subscription it refreshed, so a
/// refresh from the home screen, the tray, the classic interface, the Subscriptions page and the
/// automatic update all count. Nothing else decides anything from these values.
/// </summary>
public static class SvoRaySubscriptionRefresh
{
    /// <summary>Failed refreshes in a row after which the user is told the subscription is not updating.</summary>
    public const int WarnAfterFailures = 3;

    /// <summary>
    /// A new list with fewer than this share of the old one's servers is not taken (a truncated
    /// or half-empty answer); a short old list is not judged, a few servers may really go.
    /// </summary>
    public const double MinShareOfOldList = 0.2;

    /// <summary>Old lists shorter than this are replaced whatever their size.</summary>
    public const int MinOldCountForShrinkCheck = 10;

    /// <summary>Stamps <see cref="SubItem.LastSuccessTime"/> of <paramref name="subId"/> with <paramref name="now"/> (Unix seconds) and clears the failure count.</summary>
    public static async Task MarkSucceededAsync(string? subId, long now)
    {
        // A fresh copy, so the row the download just wrote (usage, title, routing) is not put back.
        if (await AppManager.Instance.GetSubItem(subId) is not { } sub)
        {
            return;
        }
        sub.LastSuccessTime = now;
        sub.FailedRefreshCount = 0;
        await SQLiteHelper.Instance.UpdateAsync(sub);
    }

    /// <summary>
    /// Counts one more failed refresh of <paramref name="subId"/> and returns the subscription
    /// with the new count, or null when it is gone.
    /// </summary>
    public static async Task<SubItem?> MarkFailedAsync(string? subId)
    {
        if (await AppManager.Instance.GetSubItem(subId) is not { } sub)
        {
            return null;
        }
        sub.FailedRefreshCount++;
        await SQLiteHelper.Instance.UpdateAsync(sub);
        return sub;
    }

    /// <summary>
    /// Whether the failure just counted deserves a notice: the third in a row, then again every
    /// twelfth (the scheduler retries every half hour), so it is not repeated on each attempt.
    /// </summary>
    public static bool ShouldNotify(int failedCount)
    {
        return failedCount == WarnAfterFailures || (failedCount > WarnAfterFailures && failedCount % 12 == 0);
    }

    /// <summary>Whether a new list of <paramref name="newCount"/> servers is too small to replace one of <paramref name="oldCount"/>.</summary>
    public static bool IsTooSmall(int oldCount, int newCount)
    {
        return oldCount >= MinOldCountForShrinkCheck && newCount < oldCount * MinShareOfOldList;
    }

    /// <summary>The notice text for <paramref name="sub"/>, which has failed <see cref="WarnAfterFailures"/> times or more.</summary>
    public static string NotUpdatingMessage(SubItem sub)
    {
        var name = sub.Remarks.IsNullOrEmpty() ? sub.Url : sub.Remarks;
        if (sub.LastSuccessTime <= 0)
        {
            return string.Format(ResUI.SvoRaySubscriptionNotUpdatingNever, name);
        }
        var last = DateTimeOffset.FromUnixTimeSeconds(sub.LastSuccessTime).LocalDateTime.ToString("g");
        return string.Format(ResUI.SvoRaySubscriptionNotUpdating, name, last);
    }
}
