namespace ServiceLib.Common;

/// <summary>
/// The kind of a notice that was raised with only "is it an error". SvoRay's own code passes
/// "not an error" only for something it knows was done (saved, copied, switched on); one that
/// ends in an ellipsis says something is still under way, so it is not shown as done yet. A
/// notice that warns, or whose outcome the caller does not know, names its kind itself.
/// </summary>
public static class SvoRayNotice
{
    /// <summary>
    /// v2rayN's own notices (NoticeManager), which pages pass on without knowing what they say:
    /// the known failures are errors, the known confirmations successes, and anything else - a
    /// validator's remark, a config generator's message - neutral, never a check mark.
    /// </summary>
    public static ESvoRayNoticeKind KindOfV2rayN(string? message)
    {
        if (message.IsNullOrEmpty())
        {
            return ESvoRayNoticeKind.Info;
        }
        if (SvoRayServerRows.IsFailureNotice(message))
        {
            return ESvoRayNoticeKind.Error;
        }
        string[] successes =
        [
            ResUI.OperationSuccess,
            ResUI.BatchExportURLSuccessfully,
            ResUI.SuccessfullyImportedCustomServer,
            ResUI.SuccessfullyImportedServerViaScan,
        ];
        return successes.Contains(message) || Matches(ResUI.SuccessfullyImportedServerViaClipboard, message!)
            ? ESvoRayNoticeKind.Success
            : ESvoRayNoticeKind.Info;
    }

    /// <summary>A message made from a format with one "{0}" in it.</summary>
    private static bool Matches(string format, string message)
    {
        var at = format.IndexOf("{0}", StringComparison.Ordinal);
        if (at < 0)
        {
            return format == message;
        }
        var head = format[..at];
        var tail = format[(at + 3)..];
        return message.Length > head.Length + tail.Length
            && message.StartsWith(head, StringComparison.Ordinal)
            && message.EndsWith(tail, StringComparison.Ordinal);
    }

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

    /// <summary>
    /// Whether the title bar's notice pill stays centred on the window. It is, with the same
    /// margin on both sides as the caption buttons take on the right, unless it would not fit
    /// there; then it may use the free space on the left too (the window's title fades out while
    /// a notice shows), so a long error is not cut in half in a narrow window.
    /// </summary>
    /// <param name="barWidth">The title bar's width.</param>
    /// <param name="pillWidth">The pill's width with its whole text.</param>
    /// <param name="sideMargin">The margin on each side when centred: the caption buttons and a gap.</param>
    public static bool PillFitsCentred(double barWidth, double pillWidth, double sideMargin)
        => pillWidth <= barWidth - (2 * sideMargin);

    /// <summary>
    /// Whether the pill's text is cut even with the free space on the left: the pill then shows
    /// its whole text in a tooltip.
    /// </summary>
    /// <param name="leftMargin">The pill's margin on the left when it is not centred.</param>
    public static bool PillTrimmed(double barWidth, double pillWidth, double sideMargin, double leftMargin)
        => pillWidth > barWidth - leftMargin - sideMargin;
}
