namespace ServiceLib.Common;

/// <summary>Shortening text that does not fit, for the views.</summary>
public static class SvoRayTextTrim
{
    public const string Ellipsis = "…";

    /// <summary>
    /// <paramref name="text"/> cut in the middle with "…" so that <paramref name="measure"/> finds
    /// it no wider than <paramref name="width"/>: the start and, longer, the end stay, so a path
    /// keeps its drive and the folder it leads to. The text as is when it fits; "…" alone when
    /// not even that fits. A character outside the basic plane is never split.
    /// </summary>
    public static string Middle(string? text, double width, Func<string, double> measure)
    {
        if (text.IsNullOrEmpty() || measure(text!) <= width)
        {
            return text ?? "";
        }

        // The most characters that still fit, found by halving: more kept is never narrower.
        string? best = null;
        int low = 0, high = text!.Length - 1;
        while (low <= high)
        {
            var kept = (low + high) / 2;
            var candidate = Cut(text, kept);
            if (measure(candidate) <= width)
            {
                best = candidate;
                low = kept + 1;
            }
            else
            {
                high = kept - 1;
            }
        }
        return best ?? Ellipsis;
    }

    /// <summary><paramref name="kept"/> characters of <paramref name="text"/>: a third from the start, the rest from the end.</summary>
    private static string Cut(string text, int kept)
    {
        var head = kept / 3;
        var tail = kept - head;
        if (head > 0 && char.IsHighSurrogate(text[head - 1]))
        {
            head--;
        }
        var tailStart = text.Length - tail;
        if (tail > 0 && char.IsLowSurrogate(text[tailStart]))
        {
            tailStart++;
        }
        return string.Concat(text.AsSpan(0, head), Ellipsis, text.AsSpan(tailStart));
    }
}
