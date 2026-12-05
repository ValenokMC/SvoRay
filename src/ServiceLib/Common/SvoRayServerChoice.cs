namespace ServiceLib.Common;

/// <summary>
/// Which server takes the place of the active one when it has disappeared (a subscription
/// refresh dropped it, the user removed it): one of the same subscription first, so a person
/// connected through one provider is not moved to another's server, then any.
/// </summary>
public static class SvoRayServerChoice
{
    /// <param name="sameSubscription">The servers of the subscription the active one was in; may be null or empty.</param>
    /// <param name="selectedSubscription">The servers of the subscription shown on the Servers page.</param>
    /// <param name="all">Every server.</param>
    public static ProfileItem? Replacement(
        IEnumerable<ProfileItem>? sameSubscription,
        IEnumerable<ProfileItem>? selectedSubscription,
        IEnumerable<ProfileItem>? all)
    {
        return First(sameSubscription) ?? First(selectedSubscription) ?? First(all);
    }

    private static ProfileItem? First(IEnumerable<ProfileItem>? servers)
    {
        var list = servers?.ToList();
        return list?.FirstOrDefault(t => t.Port > 0) ?? list?.FirstOrDefault();
    }
}
