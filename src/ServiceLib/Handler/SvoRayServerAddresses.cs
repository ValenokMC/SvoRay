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
    private static IReadOnlyList<KillSwitchPort>? _currentPorts;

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
    /// The ports of the server SvoRay connects to now (<see cref="SvoRayKillSwitchServerPorts"/>);
    /// null when unknown, and then the kill switch allows its addresses on every port.
    /// </summary>
    public static IReadOnlyList<KillSwitchPort>? CurrentPorts
    {
        get
        {
            lock (_lock)
            {
                return _currentPorts;
            }
        }
    }

    /// <summary><see cref="Current"/> and <see cref="CurrentPorts"/>, read at once: always one server's.</summary>
    public static (IReadOnlyList<IPAddress> Addresses, IReadOnlyList<KillSwitchPort>? Ports) CurrentWithPorts
    {
        get
        {
            lock (_lock)
            {
                return (_current, _currentPorts);
            }
        }
    }

    /// <summary>
    /// The last addresses found for <paramref name="host"/>; empty when none. The core's DNS gets
    /// them as <c>hosts</c>, so it dials exactly what the kill switch permits.
    /// </summary>
    public static IReadOnlyList<IPAddress> KnownFor(string host)
    {
        lock (_lock)
        {
            return _known.TryGetValue(host, out var found) ? found : [];
        }
    }

    /// <summary>
    /// The known addresses of those of <paramref name="domains"/> that are server names, keyed by
    /// name, in the form the core's DNS <c>hosts</c> takes. One source of truth: the kill switch
    /// permits these same addresses, and the core needs no lookup to find its own server.
    /// </summary>
    public static Dictionary<string, List<string>> HostsFor(IEnumerable<string> domains)
    {
        var hosts = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var domain in domains)
        {
            var known = KnownFor(domain);
            if (known.Count > 0)
            {
                hosts[domain] = known.Select(item => item.ToString()).ToList();
            }
        }
        return hosts;
    }

    /// <summary>
    /// Finds the addresses of <paramref name="host"/> and makes them <see cref="Current"/>.
    /// </summary>
    /// <param name="lookup">The DNS lookup; it may throw or time out.</param>
    /// <param name="preferKnown">
    /// Use a remembered answer without asking - true while the kill switch blocks the lookup.
    /// </param>
    /// <param name="ports">
    /// The server's ports, made <see cref="CurrentPorts"/> with the addresses; null when unknown.
    /// </param>
    public static async Task<IReadOnlyList<IPAddress>> ResolveAsync(
        string? host,
        Func<string, Task<IPAddress[]>> lookup,
        bool preferKnown,
        IReadOnlyList<KillSwitchPort>? ports = null)
    {
        host = host?.Trim();
        if (host.IsNullOrEmpty())
        {
            return SetCurrent([], null);
        }
        if (IPAddress.TryParse(host, out var literal))
        {
            return SetCurrent([literal], ports);
        }

        IReadOnlyList<IPAddress>? known;
        lock (_lock)
        {
            _known.TryGetValue(host!, out known);
        }
        if (preferKnown && known is { Count: > 0 })
        {
            return SetCurrent(known, ports);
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
                return SetCurrent(found, ports);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay server address: lookup failed, {ex.GetType().Name}");
        }

        return SetCurrent(known ?? [], ports);
    }

    /// <summary>How long to wait before each new try after a lookup that found nothing.</summary>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays =
    [
        TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2),
    ];

    /// <summary>
    /// Looks again, with growing pauses, after a lookup that found nothing - at logon the network
    /// is often not up yet, and the kill switch would run without the server's address (and a
    /// program talking to the server directly would be cut off) until the next connect.
    /// </summary>
    /// <param name="resolve">One lookup; it makes the addresses current itself (see <see cref="ResolveAsync"/>).</param>
    /// <param name="stillWanted">False once the server in use is another one: the retry stops.</param>
    /// <returns>True when a try found addresses.</returns>
    public static async Task<bool> RetryWhileEmptyAsync(
        Func<Task<IReadOnlyList<IPAddress>>> resolve,
        Func<Task<bool>> stillWanted,
        IReadOnlyList<TimeSpan> delays,
        Func<TimeSpan, Task> delay)
    {
        foreach (var wait in delays)
        {
            await delay(wait);
            if (!await stillWanted())
            {
                return false;
            }
            if ((await resolve()).Count > 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Forgets everything; for tests.</summary>
    public static void Reset()
    {
        lock (_lock)
        {
            _known.Clear();
            _current = [];
            _currentPorts = null;
        }
    }

    private static IReadOnlyList<IPAddress> SetCurrent(IReadOnlyList<IPAddress> addresses, IReadOnlyList<KillSwitchPort>? ports)
    {
        lock (_lock)
        {
            _current = addresses;
            _currentPorts = ports;
        }
        return addresses;
    }
}
