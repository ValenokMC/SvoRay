namespace ServiceLib.Handler;

/// <summary>
/// The current VPN server's addresses, and the last ones found for every server name.
/// </summary>
/// <remarks>
/// The name is looked up through Windows, whose DNS the kill switch blocks while it holds - and
/// it holds through a switch between proxy and TUN. A lookup made then fails after a 5-second
/// wait, and the server's address would drop out of both the routes TUN keeps past the tunnel and
/// the kill switch's exceptions: a program that connects to the server directly would be cut off.
/// So the last answer is remembered, and used without asking while the kill switch is up.
/// </remarks>
public static class SvoRayServerAddresses
{
    private static readonly Lock _lock = new();
    private static readonly Dictionary<string, IReadOnlyList<IPAddress>> _known = new(StringComparer.OrdinalIgnoreCase);
    private static IReadOnlyList<IPAddress> _current = [];

    /// <summary>The addresses of the server SvoRay connects to now; empty when unknown.</summary>
    public static IReadOnlyList<IPAddress> Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    /// <summary>
    /// Finds the addresses of <paramref name="host"/> and makes them <see cref="Current"/>.
    /// </summary>
    /// <param name="lookup">The DNS lookup; it may throw or time out.</param>
    /// <param name="preferKnown">
    /// Use a remembered answer without asking - true while the kill switch blocks the lookup.
    /// </param>
    public static async Task<IReadOnlyList<IPAddress>> ResolveAsync(
        string? host,
        Func<string, Task<IPAddress[]>> lookup,
        bool preferKnown)
    {
        return SetCurrent(await LookupAsync(host, lookup, preferKnown));
    }

    /// <summary>
    /// Finds the addresses of every one of <paramref name="hosts"/> - the servers the automatic
    /// choice may move between (<see cref="SvoRayAutoServer.HostsToKeep"/>) - and makes all of
    /// them <see cref="Current"/>, the first host's first.
    /// </summary>
    public static async Task<IReadOnlyList<IPAddress>> ResolveAllAsync(
        IEnumerable<string?> hosts,
        Func<string, Task<IPAddress[]>> lookup,
        bool preferKnown)
    {
        var found = await Task.WhenAll(hosts
            .Select(host => host?.Trim())
            .Where(host => host.IsNotEmpty())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(host => LookupAsync(host, lookup, preferKnown)));
        return SetCurrent(found.SelectMany(addresses => addresses).Distinct().ToList());
    }

    private static async Task<IReadOnlyList<IPAddress>> LookupAsync(
        string? host,
        Func<string, Task<IPAddress[]>> lookup,
        bool preferKnown)
    {
        host = host?.Trim();
        if (host.IsNullOrEmpty())
        {
            return [];
        }
        if (IPAddress.TryParse(host, out var literal))
        {
            return [literal];
        }

        IReadOnlyList<IPAddress>? known;
        lock (_lock)
        {
            _known.TryGetValue(host!, out known);
        }
        if (preferKnown && known is { Count: > 0 })
        {
            return known;
        }

        try
        {
            var found = (await lookup(host!))
                .Where(a => a.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                .Distinct()
                .ToList();
            if (found.Count > 0)
            {
                lock (_lock)
                {
                    _known[host!] = found;
                }
                return found;
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay server address: lookup failed, {ex.GetType().Name}");
        }

        return known ?? [];
    }

    /// <summary>Forgets everything; for tests.</summary>
    public static void Reset()
    {
        lock (_lock)
        {
            _known.Clear();
            _current = [];
        }
    }

    private static IReadOnlyList<IPAddress> SetCurrent(IReadOnlyList<IPAddress> addresses)
    {
        lock (_lock)
        {
            _current = addresses;
        }
        return addresses;
    }
}
