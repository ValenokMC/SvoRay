namespace ServiceLib.Common;

/// <summary>
/// The FreeTurn client options an expert can set over what the <c>freeturn://</c> link says,
/// on the Bypass page («Дополнительно: FreeTurn»). They apply to every FreeTurn connection:
/// they are about the user's own network and VK, not about the server, and the server's choice
/// stays the default - each value unset (0 or empty) keeps the link's, or the client's own.
/// </summary>
public sealed record SvoRayFreeTurnOptions(int Streams = 0, int StreamsPerCred = 0, string? Transport = null)
{
    /// <summary>The transports to the VK relay; empty keeps the link's.</summary>
    public static IReadOnlyList<string> Transports { get; } = ["", "udp", "tcp"];

    public static SvoRayFreeTurnOptions None { get; } = new();

    public static SvoRayFreeTurnOptions From(SvoRayItem? item) => item is null
        ? None
        : new(item.FreeTurnStreams, item.FreeTurnStreamsPerCred, item.FreeTurnTransport.NullIfEmpty());

    /// <summary>A stream count the page accepts: 0 for the link's, or 1 to <see cref="SvoRayFreeTurnLink.MaxStreams"/>.</summary>
    public static bool IsValidStreams(int value) => value is >= 0 and <= SvoRayFreeTurnLink.MaxStreams;

    public static bool IsValidTransport(string? value) => Transports.Contains(value ?? string.Empty);

    /// <summary>
    /// <paramref name="link"/> with the options set here in place of its own; a value out of range
    /// (a config edited by hand) is ignored, so the client is never given what it would refuse.
    /// </summary>
    public SvoRayFreeTurnLink ApplyTo(SvoRayFreeTurnLink link)
    {
        var result = link;
        if (Streams > 0 && IsValidStreams(Streams))
        {
            result = result with { Streams = Streams };
        }
        if (StreamsPerCred > 0 && IsValidStreams(StreamsPerCred))
        {
            result = result with { StreamsPerCred = StreamsPerCred };
        }
        if (Transport.IsNotEmpty() && IsValidTransport(Transport))
        {
            result = result with { Transport = Transport };
        }
        return result;
    }

    /// <summary>Part of a client's key, so a change of options starts a client with them at the next connect.</summary>
    public string Key => this == None ? string.Empty : $"n={Streams};spc={StreamsPerCred};t={Transport}";
}
