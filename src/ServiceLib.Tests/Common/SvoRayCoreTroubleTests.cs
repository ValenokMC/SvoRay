namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The lines here were recorded from Xray 26.11 and sing-box 1.14 on loopback: SvoRay's generated
/// configs pointed at a closed port, at a listener that closes every connection, and at one that
/// never answers, with a direct route to a closed port, a missing name and a blocked one.
/// </summary>
public class SvoRayCoreTroubleTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 20, 0, 0, DateTimeKind.Utc);

    // Xray at info.
    private const string XrayRefused = "2026/12/06 22:59:32.720625 [Info] [1539974595] app/proxyman/outbound: app/proxyman/outbound: failed to process outbound traffic > proxy/shadowsocks: failed to find an available destination > common/retry: [transport/internet/tcp: failed to dial to dest > dial tcp 127.0.0.1:50682: connectex: No connection could be made because the target machine actively refused it.] > common/retry: all retry attempts failed";
    private const string XrayRealityEof = "2026/12/06 22:59:46.781683 [Info] [1116663145] app/proxyman/outbound: app/proxyman/outbound: failed to process outbound traffic > proxy/vless/outbound: failed to find an available destination > common/retry: [EOF] > common/retry: all retry attempts failed";
    private const string XrayWebSocketInfo = "2026/12/06 22:59:43.427179 [Info] [1388998139] app/proxyman/outbound: app/proxyman/outbound: failed to process outbound traffic > proxy/vless/outbound: failed to find an available destination > common/retry: [transport/internet/websocket: failed to dial WebSocket > transport/internet/websocket: failed to dial to (wss://127.0.0.1:50681/ws):  > EOF] > common/retry: all retry attempts failed";
    private const string XrayDirectRefused = "2026/12/06 22:59:56.469214 [Info] [566545232] app/proxyman/outbound: app/proxyman/outbound: failed to process outbound traffic > proxy/freedom: failed to open connection to tcp:127.0.0.2:50682 > common/retry: [transport/internet/tcp: failed to dial to dest > dial tcp 127.0.0.2:50682: connectex: No connection could be made because the target machine actively refused it.] > common/retry: all retry attempts failed";

    // Xray at warning (the default).
    private const string XrayWebSocketError = "2026/12/06 22:58:50.234767 [Error] [2831117175] transport/internet/websocket: failed to dial to 127.0.0.1:50681 > EOF";
    private const string XrayNxDomain = "2026/12/06 22:59:08.267182 [Error] [1172139632] transport/internet: failed to resolve ip > app/dns: returning nil for domain nx.direct.test > app/dns: record not found";
    private const string XrayAccessProxy = "2026/12/06 22:58:40.506184 from tcp:127.0.0.1:50692 accepted tcp:site0.example:80 [socks >> proxy]";
    private const string XrayAccessDirect = "2026/12/06 22:59:04.266882 from tcp:127.0.0.1:58159 accepted tcp:127.0.0.2:50682 [socks -> direct]";
    private const string XrayAccessBlock = "2026/12/06 22:59:04.266882 from tcp:127.0.0.1:58160 accepted tcp:x.block.test:80 [socks -> block]";
    private const string XrayStarted = "2026/12/06 22:58:40.215408 [Warning] core: Xray 26.11.9 started";

    // sing-box at warn (the default).
    private const string BoxRefused = "+0300 2026-12-06 22:59:11 ERROR [2184366071 38ms] connection: open connection to site1.example:80 using outbound/shadowsocks[proxy]: dial tcp 127.0.0.1:50682: connectex: No connection could be made because the target machine actively refused it.";
    private const string BoxEof = "+0300 2026-12-06 22:59:21 ERROR [2267814437 38ms] connection: open connection to site2.example:80 using outbound/vless[proxy]: EOF";
    private const string BoxSilent = "+0300 2026-12-06 23:04:26 ERROR [3133865303 15.4s] connection: open connection to site2.example:80 using outbound/vless[proxy]: context deadline exceeded";
    private const string BoxTrojanEof = "+0300 2026-12-06 23:01:29 ERROR [2529972900 40ms] connection: open connection to site0.example:80 using outbound/trojan[proxy]: EOF";
    private const string BoxDirectRefused = "+0300 2026-12-06 22:59:30 ERROR [671811559 36ms] connection: open connection to 127.0.0.2:50682 using outbound/direct[direct]: dial tcp 127.0.0.2:50682: connectex: No connection could be made because the target machine actively refused it.";
    private const string BoxDirectNxDomain = "+0300 2026-12-06 22:59:30 ERROR [2858305102 36ms] connection: open connection to nx.direct.test:80 using outbound/direct[direct]: lookup nx.direct.test: (exchange4: NXDOMAIN | exchange6: NXDOMAIN)";

    // sing-box at info.
    private const string BoxAttempt = "+0300 2026-12-06 23:00:12 INFO [1527526815 0ms] outbound/vless[proxy]: outbound connection to site0.example:80";
    private const string BoxDirectAttempt = "+0300 2026-12-06 23:00:21 INFO [2932395916 1ms] outbound/direct[direct]: outbound connection to 127.0.0.2:50682";
    private const string BoxInbound = "+0300 2026-12-06 23:00:02 INFO [120604968 0ms] inbound/mixed[socks]: inbound connection to site1.example:80";

    [Test]
    [Arguments(XrayRefused)]
    [Arguments(XrayRealityEof)]
    [Arguments(XrayWebSocketInfo)]
    [Arguments(XrayWebSocketError)]
    [Arguments(BoxRefused)]
    [Arguments(BoxEof)]
    [Arguments(BoxSilent)]
    [Arguments(BoxTrojanEof)]
    public void Classify_ShouldCountWhatTheServerFailed(string line)
    {
        SvoRayCoreTrouble.Classify(line).Kind.Should().Be(ESvoRayCoreLineKind.ProxyFailure);
        SvoRayCoreTrouble.Classify(line + Environment.NewLine).Kind.Should().Be(ESvoRayCoreLineKind.ProxyFailure,
            "the process reader hands the line on with a line break");
    }

    [Test]
    [Arguments(XrayDirectRefused)]
    [Arguments(BoxDirectRefused)]
    [Arguments(BoxDirectNxDomain)]
    public void Classify_ShouldIgnoreDirectRoutesAndMissingNames(string line)
    {
        SvoRayCoreTrouble.Classify(line).Kind.Should().Be(ESvoRayCoreLineKind.Ignored);
    }

    [Test]
    [Arguments(XrayNxDomain)]
    [Arguments(XrayAccessDirect)]
    [Arguments(XrayAccessBlock)]
    [Arguments(XrayStarted)]
    [Arguments(BoxDirectAttempt)]
    [Arguments(BoxInbound)]
    [Arguments("[FreeTurn] dial tcp 203.0.113.1:443: i/o timeout")]
    [Arguments("")]
    public void Classify_ShouldNotCountOtherLines(string line)
    {
        SvoRayCoreTrouble.Classify(line).Kind.Should().NotBe(ESvoRayCoreLineKind.ProxyFailure);
    }

    [Test]
    public void Classify_ShouldReadTheSiteAndTheConnection()
    {
        SvoRayCoreTrouble.Classify(BoxEof).Should().Be(
            new SvoRayCoreLine(ESvoRayCoreLineKind.ProxyFailure, "2267814437", "site2.example:80"));
        SvoRayCoreTrouble.Classify(XrayWebSocketError).Connection.Should().Be("2831117175");
        SvoRayCoreTrouble.Classify(XrayAccessProxy).Should().Be(
            new SvoRayCoreLine(ESvoRayCoreLineKind.ProxyAttempt, null, "site0.example:80"));
        SvoRayCoreTrouble.Classify(BoxAttempt).Kind.Should().Be(ESvoRayCoreLineKind.ProxyAttempt);
    }

    [Test]
    public void Classify_ShouldCountTheInPlaceSwitchCandidatesAsTheServer()
    {
        SvoRayCoreTrouble.Classify(BoxEof.Replace("[proxy]", "[proxy-3]")).Kind.Should().Be(ESvoRayCoreLineKind.ProxyFailure);
        SvoRayCoreTrouble.Classify(XrayAccessProxy.Replace(">> proxy]", ">> proxy-2]")).Kind.Should().Be(ESvoRayCoreLineKind.ProxyAttempt);
        SvoRayCoreTrouble.IsProxyTag("proxy-").Should().BeFalse();
        SvoRayCoreTrouble.IsProxyTag("proxyfoo").Should().BeFalse();
    }

    [Test]
    public void Classify_ShouldIgnoreAConnectionThatEndedAfterItWasUp()
    {
        const string line = "2026/12/06 22:59:43.427179 [Info] [1388998139] app/proxyman/outbound: app/proxyman/outbound: failed to process outbound traffic > proxy/vless/outbound: connection ends > io: read/write on closed pipe";
        SvoRayCoreTrouble.Classify(line).Kind.Should().Be(ESvoRayCoreLineKind.Ignored);
        SvoRayCoreTrouble.Classify(line.Replace("io: read/write on closed pipe", "EOF")).Kind
            .Should().NotBe(ESvoRayCoreLineKind.ProxyFailure, "the server was reached; it may only have passed on the site's close");
    }

    [Test]
    public void Feed_ShouldAskForACheckWhenManySitesFailThroughTheServer()
    {
        var trouble = new SvoRayCoreTrouble();
        var lines = Sites(SvoRayCoreTrouble.MinFailures);

        for (var i = 0; i < lines.Count - 1; i++)
        {
            trouble.Feed(lines[i], Now.AddSeconds(i)).Should().BeFalse($"{i + 1} failures are not enough yet");
        }
        trouble.Feed(lines[^1], Now.AddSeconds(lines.Count)).Should().BeTrue();
        trouble.LastTriggerUtc.Should().Be(Now.AddSeconds(lines.Count));
    }

    [Test]
    public void Feed_ShouldWorkFromXrayLinesWithoutSites()
    {
        var trouble = new SvoRayCoreTrouble();
        for (var i = 0; i < SvoRayCoreTrouble.MinFailures - 1; i++)
        {
            // Xray repeats a dial error while it retries: each connection counts once.
            var line = XrayWebSocketError.Replace("2831117175", $"{1000 + i}");
            trouble.Feed(line, Now).Should().BeFalse();
            trouble.Feed(line, Now.AddMilliseconds(200)).Should().BeFalse();
        }
        trouble.Feed(XrayRealityEof, Now.AddSeconds(1)).Should().BeTrue();
    }

    [Test]
    public void Feed_ShouldCountEachConnectionOnce()
    {
        var trouble = new SvoRayCoreTrouble();
        for (var i = 0; i < 20; i++)
        {
            trouble.Feed(XrayWebSocketError, Now.AddMilliseconds(100 * i)).Should().BeFalse();
        }
    }

    [Test]
    public void Feed_ShouldNotBlameTheServerForOneSite()
    {
        var trouble = new SvoRayCoreTrouble();
        for (var i = 0; i < 20; i++)
        {
            // An app retrying one dead site: many failures, two sites.
            var line = BoxEof.Replace("2267814437", $"{1000 + i}").Replace("site2.example", i % 2 == 0 ? "dead.example" : "Dead.Example");
            trouble.Feed(line, Now.AddMilliseconds(100 * i)).Should().BeFalse();
        }
    }

    [Test]
    public void Feed_ShouldForgetFailuresOlderThanTheWindow()
    {
        var trouble = new SvoRayCoreTrouble();
        var lines = Sites(SvoRayCoreTrouble.MinFailures);
        var step = SvoRayCoreTrouble.Window / (SvoRayCoreTrouble.MinFailures - 1) + TimeSpan.FromSeconds(1);
        for (var i = 0; i < lines.Count; i++)
        {
            trouble.Feed(lines[i], Now + step * i).Should().BeFalse("the first failures fell out of the window");
        }
    }

    [Test]
    public void Feed_ShouldWantAHighShareWhenTheCoreReportsItsAttempts()
    {
        var trouble = new SvoRayCoreTrouble();
        // Xray's access log: many connections went to the server, few failed.
        for (var i = 0; i < 20; i++)
        {
            trouble.Feed(XrayAccessProxy.Replace("site0", $"site{i}"), Now).Should().BeFalse();
        }
        var fired = false;
        for (var i = 0; i < SvoRayCoreTrouble.MinFailures; i++)
        {
            fired |= trouble.Feed(XrayRefused.Replace("1539974595", $"{1000 + i}"), Now.AddSeconds(1));
        }
        fired.Should().BeFalse("5 of 20 is not most of them");

        SvoRayCoreTrouble.IsTrouble(5, 5, 0).Should().BeTrue("no attempts reported: the count decides");
        SvoRayCoreTrouble.IsTrouble(5, 5, 8).Should().BeTrue();
        SvoRayCoreTrouble.IsTrouble(5, 5, 9).Should().BeFalse();
        SvoRayCoreTrouble.IsTrouble(4, 4, 0).Should().BeFalse();
        SvoRayCoreTrouble.IsTrouble(10, 2, 0).Should().BeFalse();
    }

    [Test]
    public void Feed_ShouldNotCountIgnoredFailures()
    {
        var trouble = new SvoRayCoreTrouble();
        for (var i = 0; i < 20; i++)
        {
            trouble.Feed(BoxDirectRefused.Replace("671811559", $"{1000 + i}").Replace("127.0.0.2", $"10.0.0.{i}"), Now).Should().BeFalse();
            trouble.Feed(BoxDirectNxDomain.Replace("2858305102", $"{2000 + i}").Replace("nx.direct", $"nx{i}.direct"), Now).Should().BeFalse();
            trouble.Feed(XrayDirectRefused.Replace("566545232", $"{3000 + i}"), Now).Should().BeFalse();
            trouble.Feed(XrayNxDomain.Replace("1172139632", $"{4000 + i}"), Now).Should().BeFalse();
        }
    }

    [Test]
    public void Feed_ShouldWaitOutTheCooldown()
    {
        var trouble = new SvoRayCoreTrouble();
        FeedAll(trouble, Sites(SvoRayCoreTrouble.MinFailures, 0), Now).Should().BeTrue();

        var soon = Now + SvoRayCoreTrouble.Cooldown - TimeSpan.FromSeconds(1);
        FeedAll(trouble, Sites(SvoRayCoreTrouble.MinFailures, 100), soon).Should().BeFalse("rate-limited");

        var later = Now + SvoRayCoreTrouble.Cooldown;
        FeedAll(trouble, Sites(SvoRayCoreTrouble.MinFailures, 200), later).Should().BeTrue();
    }

    [Test]
    public void Feed_ShouldWaitLongerOnAMeteredConnection()
    {
        var trouble = new SvoRayCoreTrouble();
        FeedAll(trouble, Sites(SvoRayCoreTrouble.MinFailures, 0), Now, metered: true).Should().BeTrue();

        var after = Now + SvoRayCoreTrouble.Cooldown + TimeSpan.FromSeconds(1);
        FeedAll(trouble, Sites(SvoRayCoreTrouble.MinFailures, 100), after, metered: true).Should().BeFalse();
        FeedAll(trouble, Sites(SvoRayCoreTrouble.MinFailures, 200), Now + SvoRayCoreTrouble.CooldownFor(true), metered: true)
            .Should().BeTrue();
        SvoRayCoreTrouble.CooldownFor(true).Should().Be(SvoRayCoreTrouble.Cooldown * SvoRayMetered.IntervalFactor);
    }

    [Test]
    public void Feed_ShouldAskTheMeteredStateOnlyWhenACheckIsDue()
    {
        var trouble = new SvoRayCoreTrouble();
        var asked = 0;
        var lines = Sites(SvoRayCoreTrouble.MinFailures);
        foreach (var line in lines.Take(lines.Count - 1))
        {
            trouble.Feed(line, Now, () => { asked++; return false; });
        }
        trouble.Feed(XrayAccessProxy, Now, () => { asked++; return false; });
        asked.Should().Be(0);
    }

    [Test]
    public void Reset_ShouldForgetTheFailuresButKeepTheRateLimit()
    {
        var trouble = new SvoRayCoreTrouble();
        var lines = Sites(SvoRayCoreTrouble.MinFailures);
        FeedAll(trouble, lines.Take(lines.Count - 1), Now).Should().BeFalse();
        trouble.Reset();
        trouble.Feed(lines[^1], Now).Should().BeFalse("the earlier failures were forgotten");

        FeedAll(trouble, Sites(SvoRayCoreTrouble.MinFailures, 100), Now).Should().BeTrue();
        trouble.Reset();
        FeedAll(trouble, Sites(SvoRayCoreTrouble.MinFailures, 200), Now.AddSeconds(5)).Should().BeFalse("still within the cooldown");
    }

    /// <summary>sing-box failures for <paramref name="count"/> different sites, each its own connection.</summary>
    private static List<string> Sites(int count, int first = 0)
    {
        string[] kinds = [BoxRefused, BoxEof, BoxSilent, BoxTrojanEof];
        return Enumerable.Range(first, count)
            .Select(i => SvoRayCoreTrouble.Classify(kinds[i % kinds.Length]) is var parsed
                ? kinds[i % kinds.Length].Replace(parsed.Connection!, $"{900000 + i}").Replace(parsed.Destination!, $"site{i}.example:443")
                : string.Empty)
            .ToList();
    }

    private static bool FeedAll(SvoRayCoreTrouble trouble, IEnumerable<string> lines, DateTime at, bool metered = false)
    {
        var fired = false;
        foreach (var line in lines)
        {
            fired |= trouble.Feed(line, at, () => metered);
        }
        return fired;
    }
}
