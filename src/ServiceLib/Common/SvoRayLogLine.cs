using System.Globalization;

namespace ServiceLib.Common;

/// <summary>What a log line is about, for its colour on the Log page.</summary>
public enum ESvoRayLogKind
{
    Normal,
    Warning,
    Error,

    /// <summary>A line of the FreeTurn relay, which SvoRay prefixes with <see cref="SvoRayLogLine.FreeTurnPrefix"/>.</summary>
    FreeTurn,
}

/// <summary>
/// One core log line in the short form the Log page shows: the time without fractions of a
/// second, the date only for a line of another day (<see cref="Date"/>, empty for today), and what
/// kind of line it is. <see cref="Raw"/> keeps the line as it came, for copying.
/// </summary>
/// <remarks>
/// The stamps it knows: Xray's "2026/11/29 10:40:43.703385", v2rayN's own notices (the same with
/// the culture's date separator, "2026.11.29 10:40:43" in Russian) and sing-box's
/// "+0300 2026-11-29 10:40:43". A line without one is shown as it is, with no time.
/// </remarks>
public sealed record SvoRayLogLine(string Raw, string Date, string Time, string Message, ESvoRayLogKind Kind)
{
    /// <summary>What SvoRay puts before each line of the FreeTurn relay.</summary>
    public const string FreeTurnPrefix = "[FreeTurn] ";

    // Colour codes, should a core write them into the pipe.
    private static readonly Regex AnsiCodes = new(@"\x1B\[[0-9;]*[A-Za-z]", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Stamp = new(
        @"^(?:[+-]\d{4} )?(?<y>\d{4})[/.\-](?<m>\d{2})[/.\-](?<d>\d{2})[ T](?<t>\d{2}:\d{2}:\d{2})(?:[.,]\d+)?\s+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Xray: [Error] / [Warning]; sing-box: ERROR / WARN (FATAL and PANIC end it).
    private static readonly Regex Level = new(
        @"^(?:\[(?<x>Error|Warning)\]|(?<s>ERROR|FATAL|PANIC|WARN)\b)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static SvoRayLogLine Parse(string raw, DateTime today)
    {
        var text = AnsiCodes.Replace(raw ?? string.Empty, string.Empty).TrimEnd('\r', '\n');
        var day = string.Empty;
        var time = string.Empty;
        var message = text;

        var stamp = Stamp.Match(text);
        if (stamp.Success
            && DateTime.TryParseExact($"{stamp.Groups["y"].Value}-{stamp.Groups["m"].Value}-{stamp.Groups["d"].Value}",
                "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            time = stamp.Groups["t"].Value;
            day = date == today.Date ? string.Empty : date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            message = text[stamp.Length..];
        }

        var kind = ESvoRayLogKind.Normal;
        if (message.StartsWith(FreeTurnPrefix, StringComparison.Ordinal))
        {
            kind = ESvoRayLogKind.FreeTurn;
        }
        else if (Level.Match(message) is { Success: true } level)
        {
            kind = level.Groups["x"].Value == "Warning" || level.Groups["s"].Value == "WARN"
                ? ESvoRayLogKind.Warning
                : ESvoRayLogKind.Error;
        }

        return new SvoRayLogLine(raw ?? string.Empty, day, time, message, kind);
    }

    /// <summary>
    /// Whether this line says the same as <paramref name="previous"/> (the time aside), so the page
    /// can show the two as one with a count.
    /// </summary>
    public bool Repeats(SvoRayLogLine? previous)
        => previous is not null && previous.Kind == Kind && previous.Message == Message;
}
