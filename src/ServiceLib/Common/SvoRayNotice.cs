namespace ServiceLib.Common;

/// <summary>
/// The kind of a notice that was raised with only "is it an error". Most such notices confirm
/// something done (saved, copied, switched on); one that ends in an ellipsis says something is
/// still under way, so it is not shown as done yet. A notice that warns names its kind itself.
/// </summary>
public static class SvoRayNotice
{
    public static ESvoRayNoticeKind KindOf(string? message, bool isError)
    {
        if (isError)
        {
            return ESvoRayNoticeKind.Error;
        }
        var text = message?.TrimEnd() ?? string.Empty;
        return text.EndsWith('…') || text.EndsWith("...", StringComparison.Ordinal)
            ? ESvoRayNoticeKind.Info
            : ESvoRayNoticeKind.Success;
    }

    /// <summary>How long a notice stays: an error long enough to read twice, the rest briefly.</summary>
    public static TimeSpan DurationOf(ESvoRayNoticeKind kind, string? message)
    {
        var seconds = kind is ESvoRayNoticeKind.Error or ESvoRayNoticeKind.Warning ? 5.0 : 3.0;
        // A long message gets a little more time: about a second per 60 characters past 60.
        var extra = Math.Max(0, (message?.Length ?? 0) - 60) / 60.0;
        return TimeSpan.FromSeconds(Math.Min(seconds + extra, 8.0));
    }
}
