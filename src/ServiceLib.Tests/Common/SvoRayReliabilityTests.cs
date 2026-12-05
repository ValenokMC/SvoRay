namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The lower-priority reliability fixes of the December audit: the scheduler's saves, the
/// replacement of a vanished server, autostart and resume, the kill switch's folder scan, the
/// server's addresses, metered connections and the TUN address. Pure functions and fakes only.
/// </summary>
public class SvoRayReliabilityTests
{
    // --- S52: the scheduler saves only what it owns ---

    [Test]
    public async Task RecordAttempt_ShouldKeepWhatTheRefreshAndTheUserWroteMeanwhile()
    {
        // The row as the scheduler first read it, and as it is now: the refresh wrote the
        // title and the user edited the link and the interval.
        var fresh = new SubItem
        {
            Id = "sub1",
            Remarks = "Renamed by the refresh",
            Url = "https://example.com/new",
            AutoUpdateInterval = 120,
            UpdateTime = 5,
        };
        SubItem? saved = null;

        var found = await SvoRayAutoUpdate.RecordAttemptAsync("sub1", 10_000, true,
            _ => Task.FromResult<SubItem?>(fresh),
            item => { saved = item; return Task.CompletedTask; });

        found.Should().BeTrue();
        saved.Should().BeSameAs(fresh);
        saved!.Remarks.Should().Be("Renamed by the refresh");
        saved.Url.Should().Be("https://example.com/new");
        saved.AutoUpdateInterval.Should().Be(120);
        saved.UpdateTime.Should().Be(10_000);
    }

    [Test]
    public async Task RecordAttempt_ShouldRetrySoonAfterAFailure_FromTheFreshInterval()
    {
        var fresh = new SubItem { Id = "sub1", AutoUpdateInterval = 360 };
        SubItem? saved = null;

        await SvoRayAutoUpdate.RecordAttemptAsync("sub1", 100_000, false,
            _ => Task.FromResult<SubItem?>(fresh),
            item => { saved = item; return Task.CompletedTask; });

        saved!.UpdateTime.Should().Be(100_000 - (360 - SvoRayAutoUpdate.FailedRetryMinutes) * 60L);
    }

    [Test]
    public async Task RecordAttempt_ShouldWriteNothingForASubscriptionDeletedMeanwhile()
    {
        var saves = 0;

        var found = await SvoRayAutoUpdate.RecordAttemptAsync("gone", 1, true,
            _ => Task.FromResult<SubItem?>(null),
            _ => { saves++; return Task.CompletedTask; });

        found.Should().BeFalse();
        saves.Should().Be(0);
    }

    [Test]
    public void IsSubscriptionDue_ShouldWaitFourTimesLongerOnAMeteredConnection()
    {
        var sub = new SubItem { Enabled = true, AutoUpdateInterval = 60, UpdateTime = 1_000_000 };
        var twoHoursLater = 1_000_000 + 2 * 3600;

        SvoRayAutoUpdate.IsSubscriptionDue(sub, twoHoursLater).Should().BeTrue();
        SvoRayAutoUpdate.IsSubscriptionDue(sub, twoHoursLater, metered: true).Should().BeFalse();
        SvoRayAutoUpdate.IsSubscriptionDue(sub, 1_000_000 + 4 * 3600, metered: true).Should().BeTrue();
    }

    [Test]
    public void Replacement_ShouldStayInTheSubscriptionOfTheVanishedServer()
    {
        ProfileItem Server(string id, string sub, int port = 443) => new() { IndexId = id, Subid = sub, Port = port };
        var all = new[] { Server("a1", "A"), Server("b1", "B"), Server("b2", "B") };

        SvoRayServerChoice.Replacement(all.Where(t => t.Subid == "B"), all.Where(t => t.Subid == "A"), all)!
            .IndexId.Should().Be("b1");
        SvoRayServerChoice.Replacement([], all.Where(t => t.Subid == "B"), all)!
            .IndexId.Should().Be("b1", "the subscription on the Servers page is next");
        SvoRayServerChoice.Replacement(null, null, all)!.IndexId.Should().Be("a1");
        SvoRayServerChoice.Replacement(null, null, []).Should().BeNull();
    }

    [Test]
    public void Replacement_ShouldPreferAServerWithAPort()
    {
        var servers = new[]
        {
            new ProfileItem { IndexId = "group", Subid = "A", Port = 0 },
            new ProfileItem { IndexId = "real", Subid = "A", Port = 443 },
        };

        SvoRayServerChoice.Replacement(servers, null, servers)!.IndexId.Should().Be("real");
    }

    // --- S53: autostart waits for a gateway, one copy per computer ---

    [Test]
    public async Task WaitForGateway_ShouldReturnAtOnceWhenThereIsOne()
    {
        var waits = 0;

        var found = await SvoRayNetworkChange.WaitForGatewayAsync(() => true,
            TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(2), _ => { waits++; return Task.CompletedTask; });

        found.Should().BeTrue();
        waits.Should().Be(0);
    }

    [Test]
    public async Task WaitForGateway_ShouldWaitUntilOneAppears()
    {
        var checks = 0;
        var waited = TimeSpan.Zero;

        var found = await SvoRayNetworkChange.WaitForGatewayAsync(() => ++checks >= 4,
            TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(2), step => { waited += step; return Task.CompletedTask; });

        found.Should().BeTrue();
        waited.Should().Be(TimeSpan.FromSeconds(6));
    }

    [Test]
    public async Task WaitForGateway_ShouldGiveUpAtTheCap()
    {
        var waited = TimeSpan.Zero;

        var found = await SvoRayNetworkChange.WaitForGatewayAsync(() => false,
            TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(2), step => { waited += step; return Task.CompletedTask; });

        found.Should().BeFalse("the caller goes on as it did before the wait");
        waited.Should().Be(TimeSpan.FromSeconds(60));
    }

    [Test]
    public void InstanceName_ShouldBeSharedByEveryLogonSession()
    {
        var name = SvoRayInstance.GlobalName("0123abcd");

        name.Should().Be(@"Global\0123abcd");
        SvoRayInstance.IsGlobal(name).Should().BeTrue();
        SvoRayInstance.IsGlobal("0123abcd").Should().BeFalse("a bare name is per session");
    }

    // --- S51: the kill switch's folder scan ---

    private static SvoRayTrustedAppsCache Cache(
        Func<string> signature, List<string> scans, string[] problems, Func<DateTime> now, List<string> log)
    {
        return new SvoRayTrustedAppsCache(
            signature,
            messages =>
            {
                scans.Add("scan");
                messages.AddRange(problems);
                return ["app.exe"];
            },
            now,
            TimeSpan.FromMinutes(5),
            log.Add);
    }

    [Test]
    public void TrustedAppsCache_ShouldScanOnlyWhenTheFolderChanges()
    {
        var scans = new List<string>();
        var signature = "v1";
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var cache = Cache(() => signature, scans, [], () => now, []);

        cache.Get().Should().Equal("app.exe");
        cache.Get();
        cache.Get();
        scans.Should().HaveCount(1);

        signature = "v2";
        cache.Get();
        scans.Should().HaveCount(2);
    }

    [Test]
    public void TrustedAppsCache_ShouldScanAgainWhenTheAnswerIsOld()
    {
        var scans = new List<string>();
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var cache = Cache(() => "same", scans, [], () => now, []);

        cache.Get();
        now += TimeSpan.FromMinutes(4);
        cache.Get();
        scans.Should().HaveCount(1);

        now += TimeSpan.FromMinutes(2);
        cache.Get();
        scans.Should().HaveCount(2, "a right changed on a file does not move a write time");
    }

    [Test]
    public void TrustedAppsCache_ShouldLogARepeatedConditionOnce()
    {
        var scans = new List<string>();
        var log = new List<string>();
        var signature = 0;
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var cache = Cache(() => $"v{signature}", scans, ["not trusting a copy of xray.exe"], () => now, log);

        for (signature = 0; signature < 5; signature++)
        {
            cache.Get();
        }

        scans.Should().HaveCount(5);
        log.Should().Equal("not trusting a copy of xray.exe");
    }

    [Test]
    public void TrustedAppsCache_ShouldLogAgainWhenTheConditionReturns()
    {
        var log = new List<string>();
        var problems = new[] { "not trusting a copy of xray.exe" };
        var found = new List<string>();
        var signature = "v1";
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var cache = new SvoRayTrustedAppsCache(() => signature,
            messages => { messages.AddRange(found); return []; }, () => now, TimeSpan.FromMinutes(5), log.Add);

        found.AddRange(problems);
        cache.Get();
        signature = "v2";
        found.Clear();
        cache.Get();
        signature = "v3";
        found.AddRange(problems);
        cache.Get();

        log.Should().HaveCount(2);
    }

    [Test]
    public void TrustedAppsCache_ShouldSurviveAFolderThatCannotBeRead()
    {
        var cache = new SvoRayTrustedAppsCache(() => throw new UnauthorizedAccessException(),
            _ => ["app.exe"], () => DateTime.UtcNow, TimeSpan.FromMinutes(5), _ => { });

        cache.Get().Should().Equal("app.exe");
    }

    // --- S40: the server's addresses ---

    private static readonly IReadOnlyList<TimeSpan> Backoff = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)];

    [Test]
    public async Task RetryWhileEmpty_ShouldBackOffUntilTheLookupFindsSomething()
    {
        var waits = new List<TimeSpan>();
        var attempts = 0;

        var found = await SvoRayServerAddresses.RetryWhileEmptyAsync(
            () => Task.FromResult<IReadOnlyList<IPAddress>>(++attempts < 3 ? [] : [IPAddress.Parse("203.0.113.7")]),
            () => Task.FromResult(true),
            Backoff,
            wait => { waits.Add(wait); return Task.CompletedTask; });

        found.Should().BeTrue();
        waits.Should().Equal(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30));
        attempts.Should().Be(3);
    }

    [Test]
    public async Task RetryWhileEmpty_ShouldGiveUpAfterTheLastPause()
    {
        var attempts = 0;

        var found = await SvoRayServerAddresses.RetryWhileEmptyAsync(
            () => { attempts++; return Task.FromResult<IReadOnlyList<IPAddress>>([]); },
            () => Task.FromResult(true),
            Backoff,
            _ => Task.CompletedTask);

        found.Should().BeFalse();
        attempts.Should().Be(Backoff.Count);
    }

    [Test]
    public async Task RetryWhileEmpty_ShouldStopWhenAnotherServerIsInUse()
    {
        var attempts = 0;

        var found = await SvoRayServerAddresses.RetryWhileEmptyAsync(
            () => { attempts++; return Task.FromResult<IReadOnlyList<IPAddress>>([]); },
            () => Task.FromResult(false),
            Backoff,
            _ => Task.CompletedTask);

        found.Should().BeFalse();
        attempts.Should().Be(0, "its addresses are no longer wanted");
    }

    // --- S41: metered connections ---

    [Test]
    [Arguments(1, false, false, false)] // unrestricted
    [Arguments(0, false, false, false)] // unknown
    [Arguments(2, false, false, true)] // fixed: a data limit
    [Arguments(3, false, false, true)] // variable: paid per use
    [Arguments(1, true, false, true)] // over the limit
    [Arguments(1, false, true, true)] // roaming
    public void IsMeteredCost_ShouldFollowWhatWindowsReports(int cost, bool overLimit, bool roaming, bool expected)
    {
        SvoRayMetered.IsMeteredCost(cost, overLimit, roaming).Should().Be(expected);
    }

    [Test]
    public void Stretch_ShouldMultiplyOnlyOnAMeteredConnection()
    {
        SvoRayMetered.Stretch(TimeSpan.FromMinutes(15), false).Should().Be(TimeSpan.FromMinutes(15));
        SvoRayMetered.Stretch(TimeSpan.FromMinutes(15), true).Should().Be(TimeSpan.FromMinutes(60));
        SvoRayMetered.Stretch(100L, true).Should().Be(400L);
        SvoRayAutoServer.RoundIntervalFor(false).Should().Be(SvoRayAutoServer.RoundInterval);
        SvoRayAutoServer.RoundIntervalFor(true).Should().Be(SvoRayAutoServer.RoundInterval * 4);
    }

    // --- S42: the TUN address ---

    private static SvoRayTunAddress.Network Net(string address, int prefix) => new(IPAddress.Parse(address), prefix);

    [Test]
    public void TunAddress_ShouldKeepTheDefaultWithoutAnOverlap()
    {
        SvoRayTunAddress.Pick(SvoRayTunAddress.Candidates, [Net("192.168.1.20", 24), Net("10.8.0.2", 24)])
            .Should().Be("172.18.0.1/30");
        SvoRayTunAddress.Pick(SvoRayTunAddress.Candidates, []).Should().Be("172.18.0.1/30");
    }

    [Test]
    public void TunAddress_ShouldMoveAwayFromDockerOrWslSubnets()
    {
        // WSL and Docker take wide blocks of 172.16/12: a /16 and a /20 around the default.
        SvoRayTunAddress.Pick(SvoRayTunAddress.Candidates, [Net("172.18.0.1", 16)])
            .Should().Be("172.31.255.1/30");
        SvoRayTunAddress.Pick(SvoRayTunAddress.Candidates, [Net("172.18.0.1", 16), Net("172.31.240.1", 20)])
            .Should().Be("172.30.255.1/30");
    }

    [Test]
    public void TunAddress_ShouldNotOverlapWhatItPicks()
    {
        var inUse = new[] { Net("172.18.4.1", 20), Net("10.0.0.5", 8), Net("172.29.0.1", 16) };

        var picked = SvoRayTunAddress.Pick(SvoRayTunAddress.Candidates, inUse);

        SvoRayTunAddress.TryParse(picked, out var network).Should().BeTrue();
        inUse.Any(used => SvoRayTunAddress.Overlaps(network, used)).Should().BeFalse();
        picked.Should().Be("172.31.255.1/30");
    }

    [Test]
    public void TunAddress_ShouldKeepTheDefaultWhenEveryCandidateOverlaps()
    {
        SvoRayTunAddress.Pick(SvoRayTunAddress.Candidates, [Net("172.16.0.1", 12), Net("10.0.0.1", 8)])
            .Should().Be("172.18.0.1/30");
    }

    [Test]
    public void TunAddress_ShouldLeaveTheUsersOwnAddressAlone()
    {
        SvoRayTunAddress.Effective("192.168.100.1/30", [Net("192.168.100.1", 24)]).Should().Be("192.168.100.1/30");
        SvoRayTunAddress.Effective("", [Net("172.18.0.1", 16)]).Should().Be("172.31.255.1/30");
        SvoRayTunAddress.Effective(null, []).Should().Be("172.18.0.1/30");
    }

    [Test]
    [Arguments("172.18.0.1", 30, "172.18.0.2", 29, true)]
    [Arguments("172.18.0.1", 30, "172.18.0.4", 30, false)]
    [Arguments("172.18.0.1", 30, "172.16.0.0", 12, true)]
    [Arguments("172.18.0.1", 30, "192.168.0.0", 16, false)]
    [Arguments("172.18.0.1", 30, "0.0.0.0", 0, true)]
    public void Overlaps_ShouldTestSharedAddresses(string a, int prefixA, string b, int prefixB, bool expected)
    {
        SvoRayTunAddress.Overlaps(Net(a, prefixA), Net(b, prefixB)).Should().Be(expected);
    }

    [Test]
    public void TunAddress_CandidatesShouldBeValidHostAddresses()
    {
        foreach (var candidate in SvoRayTunAddress.Candidates)
        {
            SvoRayTunAddress.TryParse(candidate, out var network).Should().BeTrue(candidate);
            network.PrefixLength.Should().Be(30);
        }
        SvoRayTunAddress.Candidates.Should().OnlyHaveUniqueItems();
    }
}
