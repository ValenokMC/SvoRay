namespace ServiceLib.Common;

/// <summary>
/// The one-time offer of the "RU set" (Russian domains go direct) to a user whose routing list is
/// empty. Never applied silently: the home screen asks, and only an accept changes the list.
/// </summary>
public static class SvoRayRussiaOffer
{
    /// <summary>
    /// Whether to ask now: not asked before, the user's list is empty, the list works as a bypass
    /// list (the other mode would be flipped by adding to it), and the selected server's
    /// subscription does not already bring rules of its own that apply.
    /// </summary>
    public static bool ShouldOffer(SvoRayItem? settings, bool serverRoutingApplies)
    {
        return settings is { RussiaSetOffered: false, RoutingMode: ESvoRayRoutingMode.BypassListed }
            && (settings.RuleDomains ?? []).Count == 0
            && !(settings.UseServerRouting && serverRoutingApplies);
    }

    /// <summary>
    /// The user said yes: the built-in set, plus the maintained list when it was downloaded, goes
    /// into the list. Only into an empty list; returns how many domains were added, 0 when
    /// nothing changed.
    /// </summary>
    public static int Accept(SvoRayItem settings, IEnumerable<string>? maintained)
    {
        settings.RussiaSetOffered = true;
        if ((settings.RuleDomains ?? []).Count > 0)
        {
            return 0;
        }
        var draft = new SvoRayRoutingDraft();
        draft.Load(settings);
        var (added, _) = draft.AddRussiaPreset();
        if (maintained is not null)
        {
            added += draft.AddDomains(maintained);
        }
        draft.ApplyTo(settings);
        return added;
    }
}
