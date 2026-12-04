using System.Buffers.Binary;

namespace ServiceLib.Handler;

/// <summary>
/// Finds the addresses of the VPN server's name through a chain of resolvers, so one blocked or
/// lying resolver does not stop the connection: DNS over HTTPS by address (1.1.1.1, 8.8.8.8,
/// Yandex 77.88.8.8), then the system's DNS (the network's own). A Russian domain goes to the
/// network's DNS first. The first non-empty answer wins.
/// </summary>
public static class SvoRayDnsResolver
{
    /// <summary>Public resolvers reachable by address, so they need no DNS to be found.</summary>
    public static readonly string[] DohServers =
    [
        "https://1.1.1.1/dns-query",
        "https://8.8.8.8/dns-query",
        "https://77.88.8.8/dns-query",
    ];

    private static readonly string[] RussianSuffixes = [".ru", ".su", ".xn--p1ai", ".рф"];

    private static readonly Lazy<HttpClient> _http = new(() => new HttpClient(new SocketsHttpHandler
    {
        UseProxy = false,
        ConnectTimeout = TimeSpan.FromSeconds(2),
    })
    {
        Timeout = TimeSpan.FromSeconds(3),
    });

    /// <summary>Whether the name is Russian, which the network's DNS answers best.</summary>
    public static bool PrefersNetworkDns(string host)
    {
        return RussianSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Asks the resolvers in order and returns the first answer that has addresses.
    /// </summary>
    /// <param name="system">The system (network) DNS lookup.</param>
    /// <param name="doh">A DNS-over-HTTPS lookup: the resolver's URL and the name.</param>
    public static async Task<IPAddress[]> ResolveAsync(
        string host,
        Func<string, Task<IPAddress[]>> system,
        Func<string, string, Task<IPAddress[]>> doh)
    {
        var steps = new List<(string Name, Func<Task<IPAddress[]>> Run)>();
        var systemStep = ("system", (Func<Task<IPAddress[]>>)(() => system(host)));
        if (PrefersNetworkDns(host))
        {
            steps.Add(systemStep);
        }
        steps.AddRange(DohServers.Select(url =>
            (url, (Func<Task<IPAddress[]>>)(() => doh(url, host)))));
        if (!PrefersNetworkDns(host))
        {
            steps.Add(systemStep);
        }

        foreach (var (name, run) in steps)
        {
            try
            {
                var found = await run();
                if (found.Length > 0)
                {
                    return found;
                }
            }
            catch (Exception ex)
            {
                Logging.SaveLog($"SvoRay DNS: {name} failed, {ex.GetType().Name}");
            }
        }
        return [];
    }

    /// <summary>One RFC 8484 lookup of the A records of <paramref name="host"/>.</summary>
    public static async Task<IPAddress[]> QueryDohAsync(string url, string host)
    {
        var query = Convert.ToBase64String(BuildQuery(host))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{url}?dns={query}");
        request.Headers.Accept.ParseAdd("application/dns-message");
        using var response = await _http.Value.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return ParseAnswer(await response.Content.ReadAsByteArrayAsync());
    }

    /// <summary>A DNS query for the A records of <paramref name="host"/>.</summary>
    public static byte[] BuildQuery(string host)
    {
        var message = new List<byte> { 0, 0, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in host.TrimEnd('.').Split('.'))
        {
            var ascii = System.Text.Encoding.ASCII.GetBytes(new System.Globalization.IdnMapping().GetAscii(label));
            if (ascii.Length is 0 or > 63)
            {
                throw new ArgumentException("Bad DNS label", nameof(host));
            }
            message.Add((byte)ascii.Length);
            message.AddRange(ascii);
        }
        message.AddRange([0, 0, 1, 0, 1]); // root, type A, class IN
        return [.. message];
    }

    /// <summary>The A and AAAA addresses of a DNS answer; empty on an error code or a bad message.</summary>
    public static IPAddress[] ParseAnswer(byte[] message)
    {
        var result = new List<IPAddress>();
        try
        {
            if (message.Length < 12 || (message[3] & 0x0F) != 0)
            {
                return [];
            }
            var questions = BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(4, 2));
            var answers = BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(6, 2));
            var pos = 12;
            for (var i = 0; i < questions; i++)
            {
                pos = SkipName(message, pos) + 4;
            }
            for (var i = 0; i < answers; i++)
            {
                pos = SkipName(message, pos);
                var type = BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(pos, 2));
                var length = BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(pos + 8, 2));
                pos += 10;
                if ((type == 1 && length == 4) || (type == 28 && length == 16))
                {
                    result.Add(new IPAddress(message.AsSpan(pos, length)));
                }
                pos += length;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            // A truncated message: keep what was read.
        }
        return [.. result];
    }

    private static int SkipName(byte[] message, int pos)
    {
        while (true)
        {
            var length = message[pos];
            if (length == 0)
            {
                return pos + 1;
            }
            if ((length & 0xC0) == 0xC0)
            {
                return pos + 2;
            }
            pos += length + 1;
        }
    }
}
