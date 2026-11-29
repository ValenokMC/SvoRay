namespace ServiceLib.Common;

/// <summary>
/// Records when a subscription's download last brought servers, for the "Updated …" line of its
/// card. Called by SubscriptionHandler.UpdateProcess for every subscription it refreshed, so a
/// refresh from the home screen, the tray, the classic interface, the Subscriptions page and the
/// automatic update all count. Display only: nothing decides anything from this time.
/// </summary>
public static class SvoRaySubscriptionRefresh
{
    /// <summary>Stamps <see cref="SubItem.LastSuccessTime"/> of <paramref name="subId"/> with <paramref name="now"/> (Unix seconds).</summary>
    public static async Task MarkSucceededAsync(string? subId, long now)
    {
        // A fresh copy, so the row the download just wrote (usage, title, routing) is not put back.
        if (await AppManager.Instance.GetSubItem(subId) is not { } sub)
        {
            return;
        }
        sub.LastSuccessTime = now;
        await SQLiteHelper.Instance.UpdateAsync(sub);
    }
}
