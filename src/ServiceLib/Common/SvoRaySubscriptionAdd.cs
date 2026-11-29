using System.Globalization;

namespace ServiceLib.Common;

/// <summary>
/// What a provider may need set before the first download of its link, or it serves nothing:
/// the fields "Add subscription" offers under "More options". Empty ones are left as they are.
/// </summary>
public sealed record SvoRaySubscriptionOptions(string? UserAgent, string? RequestHeaders, string? ConvertTarget, string? Filter)
{
    public static SvoRaySubscriptionOptions None { get; } = new(null, null, null, null);

    /// <summary>Writes the options that were filled in into a subscription about to be stored.</summary>
    public void ApplyTo(SubItem sub)
    {
        if (UserAgent.IsNotEmpty())
        {
            sub.UserAgent = UserAgent!.Trim();
        }
        if (RequestHeaders.IsNotEmpty())
        {
            sub.RequestHeaders = RequestHeaders!.Trim();
        }
        if (ConvertTarget.IsNotEmpty())
        {
            sub.ConvertTarget = ConvertTarget;
        }
        // Not trimmed: a space can be part of a regular expression.
        if (Filter.IsNotEmpty())
        {
            sub.Filter = Filter;
        }
    }
}

/// <summary>How "Add subscription" went, so the page can say it.</summary>
public enum ESvoRaySubscriptionAddResult
{
    /// <summary>A new link that brought servers; it is kept.</summary>
    Added,

    /// <summary>The link was already there and its download worked again.</summary>
    Refreshed,

    /// <summary>The link was already there; its download failed, so nothing changed.</summary>
    AlreadyThere,

    /// <summary>No servers came: a new link is not kept.</summary>
    NoServers
}

/// <summary>
/// The rules of "Add subscription" on the Subscriptions page around the home screen's import
/// (MainWindowViewModel.ImportSubscriptionAndRefreshAsync), which reports success whenever the
/// subscription has servers, even old ones after a failed download of a link already there.
/// </summary>
public static class SvoRaySubscriptionAdd
{
    /// <param name="existed">The link was a subscription before the add.</param>
    /// <param name="imported">What the import returned: the subscription has servers.</param>
    /// <param name="lastSuccessBefore"><see cref="SubItem.LastSuccessTime"/> before the add (0 for a new link).</param>
    /// <param name="lastSuccessAfter">The same after it.</param>
    public static ESvoRaySubscriptionAddResult Outcome(bool existed, bool imported, long lastSuccessBefore, long lastSuccessAfter)
    {
        if (!existed)
        {
            return imported ? ESvoRaySubscriptionAddResult.Added : ESvoRaySubscriptionAddResult.NoServers;
        }
        if (lastSuccessAfter > lastSuccessBefore)
        {
            return ESvoRaySubscriptionAddResult.Refreshed;
        }
        return imported ? ESvoRaySubscriptionAddResult.AlreadyThere : ESvoRaySubscriptionAddResult.NoServers;
    }

    /// <summary>
    /// Whether the add counts as a refresh for the automatic update: only a download that worked.
    /// Stamping a failed one would put the next automatic attempt off by a whole interval.
    /// </summary>
    public static bool CountsAsRefresh(ESvoRaySubscriptionAddResult result)
    {
        return result is ESvoRaySubscriptionAddResult.Added or ESvoRaySubscriptionAddResult.Refreshed;
    }
}

/// <summary>
/// Turns the subscription editor's fields back into values without touching the ones the user
/// left alone: v2rayN's editor binds each field, so a value nobody edited stays exactly as stored
/// (not trimmed, not turned from null into empty, an empty order not turned into 0).
/// </summary>
public static class SvoRaySubscriptionEdit
{
    /// <summary>
    /// The stored value when the field still shows it, otherwise the field's text, trimmed when
    /// <paramref name="trim"/> (never for a regular expression, where a space can matter).
    /// </summary>
    public static string? Text(string? stored, string current, bool trim)
    {
        if (current == (stored ?? string.Empty))
        {
            return stored;
        }
        return trim ? current.Trim() : current;
    }

    /// <summary>
    /// A whole number field: the stored value when the text is unchanged or empty (a binding to a
    /// number cannot take an empty text either), otherwise the parsed number. False for text that
    /// is not a whole number.
    /// </summary>
    public static bool TryNumber(int stored, string current, out int value)
    {
        value = stored;
        var text = current.Trim();
        if (text.Length == 0 || text == stored.ToString(CultureInfo.InvariantCulture))
        {
            return true;
        }
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
