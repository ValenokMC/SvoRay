namespace ServiceLib.Common;

/// <summary>What one line of the running core's output says about the server in use.</summary>
public enum ESvoRayCoreLineKind
{
    /// <summary>Nothing the detector counts.</summary>
    Other,

    /// <summary>A connection was sent to the server (Xray's access line, sing-box's "outbound connection" at info).</summary>
    ProxyAttempt,

    /// <summary>A connection through the server failed in a way that is the server's (or the way to it's) fault.</summary>
    ProxyFailure,

    /// <summary>
    /// A failure that says nothing about the server: a direct or blocked route, a name that does
    /// not exist, the app closing its own connection.
    /// </summary>
    Ignored,
}

/// <param name="Kind">What the line is.</param>
/// <param name="Connection">The core's ID of the connection, when the line carries one.</param>
/// <param name="Destination">The site the connection was for, when the line names it.</param>
public readonly record struct SvoRayCoreLine(ESvoRayCoreLineKind Kind, string? Connection = null, string? Destination = null);

/// <summary>
/// Notices from the running core's own log that many connections through the server in use fail
/// at once, so the liveness check (<see cref="SvoRayLiveness"/>) can run now instead of at its
/// next minute. It only asks for that early check: whether the server counts as not answering,
/// and whether the automatic choice moves anywhere, is still decided by the check and by
/// <see cref="SvoRayAutoServer"/>'s rules. One instance per owner; thread-safe, since the core's
/// lines arrive on the process reader's threads.
/// </summary>
/// <remarks>
/// What the cores print, read from Xray 26.11 and sing-box 1.14 on loopback:
/// <list type="bullet">
/// <item>sing-box (warn, the default) prints one ERROR line per failed connection, with the site
/// and the outbound: <c>connection: open connection to site:443 using outbound/vless[proxy]: EOF</c>,
/// <c>... dial tcp 203.0.113.1:443: connectex: No connection could be made ...</c>, or
/// <c>... context deadline exceeded</c> after 15 s for a server that does not answer. A direct
/// route fails as <c>outbound/direct[direct]</c>, a missing name as <c>lookup ...: NXDOMAIN</c>.</item>
/// <item>Xray (warning, the default) prints an access line for every connection with its outbound
/// (<c>accepted tcp:site:443 [socks &gt;&gt; proxy]</c>), but its failures mostly at info only
/// (<c>failed to process outbound traffic &gt; proxy/vless/outbound: failed to find an available
/// destination &gt; ...</c>; a direct route as <c>proxy/freedom</c>). At warning only some
/// transports report their own failed dials as errors (WebSocket:
/// <c>[Error] [id] transport/internet/websocket: failed to dial to ...</c>). So with Xray at the
/// default level most failures stay silent and only the minute check finds them; at info every
/// one counts.</item>
/// </list>
/// A failure counts once per connection (Xray repeats its dial errors while it retries). The
/// failures must name at least <see cref="MinDestinations"/> different sites, so one dead site
/// that an app keeps retrying is not the server's fault, and where the core reports its attempts
/// as well, at least <see cref="MinFailureShare"/> of them must have failed.
/// </remarks>
public sealed class SvoRayCoreTrouble
{
    /// <summary>The failures counted are those of the last this long.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(15);

    /// <summary>Failed connections in the window that make the check run early ...</summary>
    public const int MinFailures = 5;

    /// <summary>... for at least this many different sites (or connections, where the line names no site) ...</summary>
    public const int MinDestinations = 3;

    /// <summary>... and at least this share of the attempts the core reported in the window, if it reported any.</summary>
    public const double MinFailureShare = 0.6;

    /// <summary>The least time between two early checks; longer on a metered connection (<see cref="SvoRayMetered"/>).</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(1);

    public static TimeSpan CooldownFor(bool metered) => SvoRayMetered.Stretch(Cooldown, metered);

    /// <summary>
    /// When the early check fails once, a second one this long after it: two failures in a row are
    /// what makes a server count as not answering (<see cref="SvoRayLiveness.FailuresForNoResponse"/>).
    /// </summary>
    public static readonly TimeSpan ConfirmDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The tags SvoRay gives the server: <c>proxy</c>, <c>proxy-N</c> for the in-place switch
    /// candidates, and the automatic failover's standbys (<see cref="SvoRayAutoFailover.StandbyPrefix"/>).
    /// </summary>
    public static bool IsProxyTag(string? tag) =>
        tag is not null
        && (tag == Global.ProxyTag
            || (tag.StartsWith(Global.ProxyTag + "-", StringComparison.Ordinal) && tag.Length > Global.ProxyTag.Length + 1)
            || (tag.StartsWith(SvoRayAutoFailover.StandbyPrefix, StringComparison.Ordinal) && tag.Length > SvoRayAutoFailover.StandbyPrefix.Length));

    /// <summary>The outbound an Xray access line names (<c>[socks >> proxy]</c>); null for any other line.</summary>
    public static string? XrayAccessOutbound(string? line)
    {
        return line is not null && XrayAccess.Match(line) is { Success: true } access ? access.Groups["out"].Value : null;
    }

    // Xray: "from tcp:127.0.0.1:5000 accepted tcp:site:443 [socks >> proxy]" ("->" when a rule chose).
    private static readonly Regex XrayAccess = new(
        @"\baccepted (?:tcp|udp):(?<dest>\S+) \[[^\]]*?(?:->|>>) ?(?<out>[^\]\s]+)\]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Xray: "[Info] [123] app/proxyman/outbound: ... failed to process outbound traffic > proxy/vless/outbound: ...".
    private static readonly Regex XrayOutboundFailure = new(
        @"failed to process outbound traffic > proxy/(?<proto>[a-z0-9]+)(?<rest>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Xray at warning: "[Error] [123] transport/internet/websocket: failed to dial to 203.0.113.1:443 > EOF".
    private static readonly Regex XrayTransportFailure = new(
        @"\[Error\] (?:\[(?<id>\d+)\] )?transport/internet/(?<transport>[a-z0-9]+): failed to dial",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex XrayConnectionId = new(
        @"\[(?:Debug|Info|Warning|Error)\] \[(?<id>\d+)\]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // sing-box: "ERROR [123 15.4s] connection: open connection to site:443 using outbound/vless[proxy]: EOF".
    private static readonly Regex SingboxFailure = new(
        @"\b(?:ERROR|WARN)\s+\[(?<id>\d+)[^\]]*\]\s+connection: open connection to (?<dest>\S+) using outbound/(?<type>[A-Za-z0-9_-]+)\[(?<tag>[^\]]*)\]: (?<err>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // sing-box at info: "INFO [123 0ms] outbound/vless[proxy]: outbound connection to site:443".
    private static readonly Regex SingboxAttempt = new(
        @"\bINFO\s+\[(?<id>\d+)[^\]]*\]\s+outbound/(?<type>[A-Za-z0-9_-]+)\[(?<tag>[^\]]*)\]: outbound (?:packet )?connection to (?<dest>\S+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Outbounds of the cores that are not the server.</summary>
    private static readonly string[] NotServerProtocols = ["freedom", "blackhole", "dns", "loopback", "direct", "block", "reject"];

    /// <summary>Errors that are the server's or the way to it's: it cannot be reached, refuses, or breaks the handshake.</summary>
    private static readonly string[] ServerFaults =
    [
        "failed to find an available destination",
        "failed to dial",
        "i/o timeout",
        "deadline exceeded",
        "actively refused",
        "connection refused",
        "did not properly respond",
        "forcibly closed",
        "connection reset",
        "network is unreachable",
        "host is unreachable",
        "no route to host",
        "handshake",
        "reality",
        "tls:",
        "certificate",
        "EOF",
    ];

    /// <summary>Xray's handshake failures with the server, outside its dial.</summary>
    private static readonly string[] XrayHandshakeFaults = ["handshake", "reality", "tls:", "certificate"];

    /// <summary>Errors that say nothing about the server: the site's name, or the app closing its own connection.</summary>
    private static readonly string[] NotServerFaults =
    [
        "NXDOMAIN",
        "no such host",
        "record not found",
        "context canceled",
        "closed pipe",
        "use of closed network connection",
    ];

    private readonly Lock _lock = new();
    private readonly List<(DateTime At, string? Connection, string Key)> _failures = [];
    private readonly Queue<DateTime> _attempts = new();
    private DateTime? _lastTriggerUtc;
    private long _unnamed;

    /// <summary>At most this many lines of each kind are kept for the window: enough to decide, bounded under a flood.</summary>
    private const int MaxKept = 512;

    /// <summary>When the last early check was asked for (UTC); null before the first.</summary>
    public DateTime? LastTriggerUtc
    {
        get
        {
            lock (_lock)
            {
                return _lastTriggerUtc;
            }
        }
    }

    /// <summary>What one line of core output is. Lines of the app's own notices are <see cref="ESvoRayCoreLineKind.Other"/>.</summary>
    public static SvoRayCoreLine Classify(string? line)
    {
        if (string.IsNullOrWhiteSpace(line) || line.StartsWith(SvoRayLogLine.FreeTurnPrefix, StringComparison.Ordinal))
        {
            return default;
        }
        line = line.TrimEnd('\r', '\n');

        if (SingboxFailure.Match(line) is { Success: true } box)
        {
            var type = box.Groups["type"].Value;
            var tag = box.Groups["tag"].Value;
            var err = box.Groups["err"].Value;
            if (NotServer(type) || NotServer(tag) || ContainsAny(err, NotServerFaults) || err.StartsWith("lookup ", StringComparison.Ordinal))
            {
                return new(ESvoRayCoreLineKind.Ignored);
            }
            return ContainsAny(err, ServerFaults)
                ? new(ESvoRayCoreLineKind.ProxyFailure, box.Groups["id"].Value, box.Groups["dest"].Value)
                : default;
        }
        if (SingboxAttempt.Match(line) is { Success: true } boxAttempt)
        {
            return NotServer(boxAttempt.Groups["type"].Value) || NotServer(boxAttempt.Groups["tag"].Value)
                ? default
                : new(ESvoRayCoreLineKind.ProxyAttempt, boxAttempt.Groups["id"].Value, boxAttempt.Groups["dest"].Value);
        }

        if (XrayAccess.Match(line) is { Success: true } access)
        {
            return IsProxyTag(access.Groups["out"].Value)
                ? new(ESvoRayCoreLineKind.ProxyAttempt, null, access.Groups["dest"].Value)
                : default;
        }
        if (XrayOutboundFailure.Match(line) is { Success: true } failure)
        {
            if (NotServer(failure.Groups["proto"].Value))
            {
                return new(ESvoRayCoreLineKind.Ignored);
            }
            var rest = failure.Groups["rest"].Value;
            // The server could not be reached, or its handshake failed (Xray dials both as one):
            // whatever the reason, it is the server's. A connection that ended after it was up
            // ("connection ends") is not: the server may only have passed on the site's close.
            if (rest.Contains("failed to find an available destination", StringComparison.Ordinal))
            {
                return new(ESvoRayCoreLineKind.ProxyFailure, IdOf(line));
            }
            if (ContainsAny(rest, NotServerFaults) || rest.Contains("connection ends", StringComparison.Ordinal))
            {
                return new(ESvoRayCoreLineKind.Ignored);
            }
            return ContainsAny(rest, XrayHandshakeFaults)
                ? new(ESvoRayCoreLineKind.ProxyFailure, IdOf(line))
                : default;
        }
        if (XrayTransportFailure.Match(line) is { Success: true } transport)
        {
            return new(ESvoRayCoreLineKind.ProxyFailure, transport.Groups["id"].Success ? transport.Groups["id"].Value : null);
        }
        return default;
    }

    /// <summary>
    /// Takes one line of the running core's output. Returns true when an early check should run
    /// now: enough connections through the server failed in the last <see cref="Window"/>, and
    /// the last early check was at least <see cref="CooldownFor"/> ago. The counts start over
    /// after a true.
    /// </summary>
    /// <param name="line">The line as the core wrote it.</param>
    /// <param name="nowUtc">When it arrived.</param>
    /// <param name="isMetered">Whether the connection is metered (a longer cooldown); asked only when a check would be due.</param>
    public bool Feed(string? line, DateTime nowUtc, Func<bool>? isMetered = null)
    {
        var info = Classify(line);
        if (info.Kind is not (ESvoRayCoreLineKind.ProxyAttempt or ESvoRayCoreLineKind.ProxyFailure))
        {
            return false;
        }
        lock (_lock)
        {
            Prune(nowUtc);
            if (info.Kind == ESvoRayCoreLineKind.ProxyAttempt)
            {
                if (_attempts.Count < MaxKept)
                {
                    _attempts.Enqueue(nowUtc);
                }
                return false;
            }
            if (info.Connection is { } id && _failures.Any(f => f.Connection == id))
            {
                // The same connection again (Xray logs each retry of a dial).
                return false;
            }
            if (_failures.Count < MaxKept)
            {
                _failures.Add((nowUtc, info.Connection,
                    info.Destination ?? (info.Connection is { } connection ? $"#{connection}" : $"~{_unnamed++}")));
            }

            if (!IsTrouble(_failures.Count, _failures.Select(f => f.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                _attempts.Count))
            {
                return false;
            }
            if (_lastTriggerUtc is { } last && nowUtc - last < CooldownFor(isMetered?.Invoke() == true))
            {
                return false;
            }
            _lastTriggerUtc = nowUtc;
            _failures.Clear();
            _attempts.Clear();
            return true;
        }
    }

    /// <summary>
    /// Whether <paramref name="failures"/> failed connections to <paramref name="destinations"/>
    /// different sites, out of <paramref name="attempts"/> the core reported (0: it reports none),
    /// are trouble with the server rather than with a site.
    /// </summary>
    public static bool IsTrouble(int failures, int destinations, int attempts)
    {
        if (failures < MinFailures || destinations < MinDestinations)
        {
            return false;
        }
        // A failure may belong to a connection attempted just before the window.
        return attempts <= 0 || (double)failures / Math.Max(attempts, failures) >= MinFailureShare;
    }

    /// <summary>
    /// Forgets the counted lines: a new connection, another server, or a core restart. The time of
    /// the last early check stays, so the rate limit holds across them.
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            _failures.Clear();
            _attempts.Clear();
        }
    }

    private void Prune(DateTime nowUtc)
    {
        var from = nowUtc - Window;
        _failures.RemoveAll(f => f.At < from);
        while (_attempts.Count > 0 && _attempts.Peek() < from)
        {
            _attempts.Dequeue();
        }
    }

    private static string? IdOf(string line) =>
        XrayConnectionId.Match(line) is { Success: true } m ? m.Groups["id"].Value : null;

    private static bool NotServer(string value) =>
        NotServerProtocols.Contains(value, StringComparer.OrdinalIgnoreCase);

    private static bool ContainsAny(string text, string[] needles) =>
        needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));
}
