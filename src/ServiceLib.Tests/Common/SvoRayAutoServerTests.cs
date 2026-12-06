using ServiceLib.Services;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// "Automatically the fastest server": which servers take part, when a round moves to another
/// one (and when it must not), and what the home screen shows for it.
/// </summary>
public class SvoRayAutoServerTests
{
    private const string Sub = "sub-a";

    private static ProfileItem Vless(string indexId, string subId = Sub, string address = "198.51.100.1") => new()
    {
        IndexId = indexId,
        ConfigType = EConfigType.VLESS,
        Remarks = indexId,
        Address = address,
        Port = 443,
        Password = "6f1c3b1e-2d4a-4b8e-9f00-0a1b2c3d4e5f",
        Subid = subId,
    };

    private static ProfileItem Hysteria2(string indexId, string subId = Sub) => new()
    {
        IndexId = indexId,
        ConfigType = EConfigType.Hysteria2,
        Remarks = indexId,
        Address = "198.51.100.2",
        Port = 8443,
        Password = "test-password",
        Subid = subId,
    };

    private static readonly string[] Ids = ["a", "b", "c"];

    private static SvoRayAutoChoice Decide(string? current, Dictionary<string, int> delays,
        bool gameRunning = false, bool firstRound = false)
        => SvoRayAutoServer.Decide(current, Ids, delays, gameRunning, firstRound);

    #region Row ids

    [Test]
    public void RowId_ShouldRoundTripAndNotMatchServerIds()
    {
        SvoRayAutoServer.TryParseRowId(SvoRayAutoServer.RowId("sub-1"), out var subId).Should().BeTrue();
        subId.Should().Be("sub-1");

        SvoRayAutoServer.TryParseRowId("5f2a9c", out _).Should().BeFalse();
        SvoRayAutoServer.TryParseRowId(SvoRayAutoServer.RowIdPrefix, out _).Should().BeFalse("a prefix alone names no subscription");
        SvoRayAutoServer.TryParseRowId(null, out _).Should().BeFalse();
    }

    [Test]
    public void IntentOf_ShouldTellAManualPickFromTheAutoRowAndFromShowingWhatIsInUse()
    {
        SvoRayAutoServer.IntentOf("5f2a9c", showingSelection: false).Should().Be((ESvoRaySelectionIntent.Server, "5f2a9c"));
        SvoRayAutoServer.IntentOf(SvoRayAutoServer.RowId("sub-1"), showingSelection: false)
            .Should().Be((ESvoRaySelectionIntent.Auto, "sub-1"));

        SvoRayAutoServer.IntentOf("5f2a9c", showingSelection: true).Intent
            .Should().Be(ESvoRaySelectionIntent.None, "the list showing the server in use is not the user picking it");
        SvoRayAutoServer.IntentOf(SvoRayAutoServer.RowId("sub-1"), showingSelection: true).Intent
            .Should().Be(ESvoRaySelectionIntent.None, "showing the Auto row must not turn the choice on again");
        SvoRayAutoServer.IntentOf(null, showingSelection: false).Intent.Should().Be(ESvoRaySelectionIntent.None, "a heading has no ID");
    }

    [Test]
    public void ManualChoiceTurnsOff_ShouldTurnOffOnlyItsOwnSubscriptionsChoice()
    {
        var picked = Vless("a");
        var on = new SubItem { Id = Sub, AutoFastest = true };

        SvoRayAutoServer.ManualChoiceTurnsOff(picked, on, automatic: false).Should().BeTrue();
        SvoRayAutoServer.ManualChoiceTurnsOff(picked, on, automatic: true).Should().BeFalse("the choice's own move keeps it on");
        SvoRayAutoServer.ManualChoiceTurnsOff(picked, new SubItem { Id = Sub }, automatic: false).Should().BeFalse("already off");
        SvoRayAutoServer.ManualChoiceTurnsOff(picked, new SubItem { Id = "sub-b", AutoFastest = true }, automatic: false)
            .Should().BeFalse("another subscription's choice is not touched");
        SvoRayAutoServer.ManualChoiceTurnsOff(Vless("warp", ""), on, automatic: false).Should().BeFalse("a server of no subscription");
        SvoRayAutoServer.ManualChoiceTurnsOff(null, on, automatic: false).Should().BeFalse();
    }

    #endregion Row ids

    #region Candidates

    [Test]
    public void Candidates_ShouldTakeOnlyPlainServersOfThatSubscription()
    {
        var wireGuard = new ProfileItem { IndexId = "wg", ConfigType = EConfigType.WireGuard, Address = "198.51.100.3", Port = 51820, Subid = Sub };
        var group = new ProfileItem { IndexId = "group", ConfigType = EConfigType.PolicyGroup, Subid = Sub };
        var custom = new ProfileItem { IndexId = "custom", ConfigType = EConfigType.Custom, Address = "x.json", Subid = Sub };
        var broken = Vless("broken");
        broken.Port = 0;
        var profiles = new List<ProfileItem>
        {
            Vless("xhttp"), Hysteria2("hy2"), Vless("reality"),
            wireGuard, group, custom, broken,
            Vless("other", "sub-b"),
            // Servers added on their own (WARP, FreeTurn) belong to no subscription.
            Vless("standalone", ""),
            Vless("xhttp"),
        };

        SvoRayAutoServer.Candidates(Sub, profiles).Select(p => p.IndexId)
            .Should().Equal("xhttp", "hy2", "reality");
    }

    [Test]
    public void Candidates_WithTheServerInUseShouldKeepWhatEitherCoreCanRun()
    {
        var tuic = Vless("tuic");
        tuic.ConfigType = EConfigType.TUIC;
        var singbox = Vless("sb");
        var profiles = new List<ProfileItem> { Vless("a"), tuic, singbox, Hysteria2("hy2"), Vless("current") };
        ECoreType CoreOf(ProfileItem p) => p.IndexId == "sb" ? ECoreType.sing_box : ECoreType.Xray;

        var candidates = SvoRayAutoServer.Candidates(Sub, profiles, profiles[^1], CoreOf);

        candidates.Select(p => p.IndexId).Should().Equal(["a", "sb", "hy2", "current"],
            "TUIC set to run on Xray runs nowhere, and a server on the other core takes part");
        SvoRayAutoServer.OtherCoreIds(candidates, profiles[^1], CoreOf).Should().BeEquivalentTo(["sb"],
            "a move to it restarts the core");
    }

    [Test]
    public void Candidates_ShouldLeaveOutWhatTheOtherCoreCannotRun()
    {
        var xhttp = Vless("xhttp");
        xhttp.Network = nameof(ETransport.xhttp);
        var tuic = Vless("tuic");
        tuic.ConfigType = EConfigType.TUIC;
        var profiles = new List<ProfileItem> { Vless("current"), xhttp, tuic, Vless("sb") };
        // Everything but the server in use set to run on sing-box.
        ECoreType CoreOf(ProfileItem p) => p.IndexId == "current" ? ECoreType.Xray : ECoreType.sing_box;

        SvoRayAutoServer.Candidates(Sub, profiles, profiles[0], CoreOf).Select(p => p.IndexId)
            .Should().Equal(["current", "tuic", "sb"], "sing-box does not run xhttp");
    }

    [Test]
    public void Candidates_ShouldNeverTakeACoreOtherThanXrayOrSingbox()
    {
        var profiles = new List<ProfileItem> { Vless("current"), Hysteria2("hy2") };
        ECoreType CoreOf(ProfileItem p) => p.IndexId == "current" ? ECoreType.Xray : ECoreType.hysteria2;

        SvoRayAutoServer.Candidates(Sub, profiles, profiles[0], CoreOf).Select(p => p.IndexId).Should().Equal(["current"]);
    }

    [Test]
    public void Candidates_TheRunningCoresServersShouldComeFirstAtTheLimit()
    {
        var xray = Enumerable.Range(0, SvoRayAutoServer.MaxCandidates + 5).Select(i => Vless($"x{i:D3}"));
        var singbox = Enumerable.Range(0, 3).Select(i => Vless($"s{i:D3}"));
        var profiles = singbox.Concat(xray).ToList();
        ECoreType CoreOf(ProfileItem p) => p.IndexId.StartsWith('s') ? ECoreType.sing_box : ECoreType.Xray;

        var full = SvoRayAutoServer.Candidates(Sub, profiles, profiles[^1], CoreOf);
        full.Should().HaveCount(SvoRayAutoServer.MaxCandidates);
        full.Should().OnlyContain(p => p.IndexId.StartsWith('x'), "the running core's servers fill the limit first");

        var few = profiles.Where(p => p.IndexId.StartsWith('s')).Append(profiles[^1]).ToList();
        SvoRayAutoServer.Candidates(Sub, few, profiles[^1], CoreOf).Should().HaveCount(4,
            "below the limit the other core's servers take part too");
    }

    [Test]
    public void Candidates_ShouldAlwaysKeepTheServerInUse()
    {
        var profiles = Enumerable.Range(0, SvoRayAutoServer.MaxCandidates + 5).Select(i => Vless($"s{i:D3}")).ToList();
        var current = profiles[^1];

        var candidates = SvoRayAutoServer.Candidates(Sub, profiles, current, _ => ECoreType.Xray);

        candidates.Should().HaveCount(SvoRayAutoServer.MaxCandidates);
        candidates.Should().Contain(current, "the server in use is measured even past the limit");
        candidates[^1].Should().BeSameAs(current, "the subscription's order is kept");
    }

    [Test]
    public void Candidates_ShouldBeEmptyWhenTheServerInUseDoesNotTakePart()
    {
        var wireGuard = new ProfileItem { IndexId = "wg", ConfigType = EConfigType.WireGuard, Address = "198.51.100.3", Port = 51820, Subid = Sub };
        var profiles = new List<ProfileItem> { Vless("a"), Vless("b"), wireGuard };

        SvoRayAutoServer.Candidates(Sub, profiles, wireGuard, _ => ECoreType.Xray).Should().BeEmpty();
        SvoRayAutoServer.Candidates(Sub, profiles, Vless("x", "sub-b"), _ => ECoreType.Xray).Should().BeEmpty();
    }

    [Test]
    public void Candidates_ShouldBeEmptyWithoutASubscription()
    {
        SvoRayAutoServer.Candidates("", [Vless("standalone", "")]).Should().BeEmpty();
        SvoRayAutoServer.Candidates(null, [Vless("a")]).Should().BeEmpty();
    }

    [Test]
    public void Candidates_ShouldStopAtTheLimit()
    {
        var profiles = Enumerable.Range(0, SvoRayAutoServer.MaxCandidates + 5).Select(i => Vless($"s{i:D3}")).ToList();

        SvoRayAutoServer.Candidates(Sub, profiles).Should().HaveCount(SvoRayAutoServer.MaxCandidates);
    }

    #endregion Candidates

    #region Decide

    [Test]
    public void Decide_ShouldSwitchToAClearlyFasterServer()
    {
        var choice = Decide("a", new() { ["a"] = 180, ["b"] = 90, ["c"] = 120 });

        choice.Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "b", 90, 180, ESvoRayAutoReason.Faster));
    }

    [Test]
    public void Decide_ShouldKeepTheServerWhenTheGainIsWithinTheMargin()
    {
        // 15 % faster: under the 25 % share.
        Decide("a", new() { ["a"] = 200, ["b"] = 170 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Keep, "a", 200, 200, ESvoRayAutoReason.MarginNotReached));
        // 50 % faster, but only 20 ms: noise at these delays.
        Decide("a", new() { ["a"] = 40, ["b"] = 20 }).Reason.Should().Be(ESvoRayAutoReason.MarginNotReached);
    }

    [Test]
    public void Decide_FirstRoundShouldUseTheSmallerMargins()
    {
        var delays = new Dictionary<string, int> { ["a"] = 200, ["b"] = 170 };

        Decide("a", delays, firstRound: true).Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "b", 170, 200, ESvoRayAutoReason.Faster));
        Decide("a", new() { ["a"] = 100, ["b"] = 95 }, firstRound: true).Decision.Should().Be(ESvoRayAutoDecision.Keep);
    }

    [Test]
    public void Decide_ShouldKeepTheFastestServer()
    {
        Decide("b", new() { ["a"] = 180, ["b"] = 90, ["c"] = 120 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Keep, "b", 90, 90, ESvoRayAutoReason.AlreadyFastest));
    }

    [Test]
    public void Decide_ShouldLeaveAServerThatDoesNotAnswerForAnyThatDoes()
    {
        Decide("a", new() { ["a"] = -1, ["b"] = 400, ["c"] = 300 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "c", 300, -1, ESvoRayAutoReason.CurrentDead));
        Decide("a", new() { ["b"] = 400 }).ServerId.Should().Be("b", "a server not measured at all did not answer either");
    }

    [Test]
    public void Decide_ShouldNotMoveAwayFromAServerThatDoesNotTakePart()
    {
        // Another core, WireGuard, past the limit: nothing to weigh it against, so no hysteresis-free move.
        Decide("other", new() { ["a"] = 300, ["b"] = 250 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Keep, "other", -1, -1, ESvoRayAutoReason.NotTakingPart));
    }

    [Test]
    public void Decide_WhileAGameRunsShouldMoveOnlyAwayFromADeadServer()
    {
        Decide("a", new() { ["a"] = 180, ["b"] = 60 }, gameRunning: true)
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Keep, "a", 180, 180, ESvoRayAutoReason.GameRunning),
                "a switch closes the game's connection");
        Decide("a", new() { ["a"] = 0, ["b"] = 60 }, gameRunning: true)
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "b", 60, 0, ESvoRayAutoReason.CurrentDead));
        Decide("a", new() { ["a"] = 200, ["b"] = 180 }, gameRunning: true).Reason
            .Should().Be(ESvoRayAutoReason.MarginNotReached, "the margin is what kept it; the game did not matter");
    }

    [Test]
    public void Decide_ShouldReportWhenNothingAnswers()
    {
        Decide("a", new() { ["a"] = -1, ["b"] = 0 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.NoneAnswers, "a", -1, -1, ESvoRayAutoReason.NoneAnswers));
        Decide("a", []).Decision.Should().Be(ESvoRayAutoDecision.NoneAnswers);
    }

    [Test]
    public void Decide_TieShouldGoToTheEarlierServer()
    {
        Decide("a", new() { ["a"] = -1, ["b"] = 100, ["c"] = 100 }).ServerId.Should().Be("b");
    }

    private static readonly string[] MixedIds = ["a", "b", "t1", "t2"];

    private static readonly HashSet<string> OtherCore = ["t1", "t2"];

    private static SvoRayAutoChoice DecideMixed(string? current, Dictionary<string, int> delays, bool gameRunning = false)
        => SvoRayAutoServer.Decide(current, MixedIds, delays, gameRunning, firstRound: false, OtherCore);

    [Test]
    public void Decide_ShouldNeverMoveToTheOtherCoreForSpeed()
    {
        DecideMixed("a", new() { ["a"] = 300, ["b"] = 280, ["t1"] = 40 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Keep, "a", 300, 300, ESvoRayAutoReason.MarginNotReached),
                "a restart drops every connection; only a dead server is worth it");
        DecideMixed("a", new() { ["a"] = 100, ["t1"] = 20 }).Reason.Should().Be(ESvoRayAutoReason.AlreadyFastest);
        DecideMixed("a", new() { ["a"] = 200, ["b"] = 90, ["t1"] = 20 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "b", 90, 200, ESvoRayAutoReason.Faster));
    }

    [Test]
    public void Decide_DeadServerShouldPreferTheRunningCore()
    {
        DecideMixed("a", new() { ["a"] = -1, ["b"] = 400, ["t1"] = 50 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "b", 400, -1, ESvoRayAutoReason.CurrentDead),
                "a switch in place keeps the tunnel up");
    }

    [Test]
    public void Decide_WhenNothingOnTheRunningCoreAnswersShouldMoveToTheOtherCore()
    {
        DecideMixed("a", new() { ["a"] = -1, ["b"] = 0, ["t1"] = 300, ["t2"] = 120 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "t2", 120, -1, ESvoRayAutoReason.CurrentDead));
        DecideMixed("a", new() { ["t1"] = 300 }, gameRunning: true).ServerId
            .Should().Be("t1", "leaving a dead server never waits for a game");
        DecideMixed("a", new() { ["a"] = -1, ["t1"] = 100, ["t2"] = 100 }).ServerId.Should().Be("t1", "a tie goes to the earlier server");
    }

    [Test]
    public void Decide_OtherCoreUnmeasuredOrSilentShouldReportThatNothingAnswers()
    {
        DecideMixed("a", new() { ["a"] = -1 })
            .Should().Be(new SvoRayAutoChoice(ESvoRayAutoDecision.NoneAnswers, "a", -1, -1, ESvoRayAutoReason.NoneAnswers));
        DecideMixed("a", new() { ["a"] = 0, ["t1"] = -1, ["t2"] = 0 }).Decision.Should().Be(ESvoRayAutoDecision.NoneAnswers);
        DecideMixed("other", new() { ["t1"] = 50 }).Reason.Should().Be(ESvoRayAutoReason.NotTakingPart);
    }

    [Test]
    public void MayMove_OtherCoreMoveShouldFollowTheDeadServerRules()
    {
        var choice = DecideMixed("a", new() { ["a"] = -1, ["t1"] = 80 });
        var now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

        SvoRayAutoServer.MayMove(choice, liveFailures: 1, lastMoveUtc: null, now, out _).Should().BeFalse(
            "one noisy check must not restart the core");
        SvoRayAutoServer.MayMove(choice, liveFailures: 2, lastMoveUtc: now.AddMinutes(-1), now, out _).Should().BeFalse();
        SvoRayAutoServer.MayMove(choice, liveFailures: 2, lastMoveUtc: now.AddMinutes(-3), now, out _).Should().BeTrue();
    }

    [Test]
    public void IsClearlyFaster_ShouldNeedBothMargins()
    {
        SvoRayAutoServer.IsClearlyFaster(150, 200, firstRound: false).Should().BeTrue("25 % and 50 ms");
        SvoRayAutoServer.IsClearlyFaster(151, 200, firstRound: false).Should().BeFalse("under 25 %");
        SvoRayAutoServer.IsClearlyFaster(71, 100, firstRound: false).Should().BeFalse("29 ms");
        SvoRayAutoServer.IsClearlyFaster(70, 100, firstRound: false).Should().BeTrue();
        SvoRayAutoServer.IsClearlyFaster(0, 100, firstRound: false).Should().BeFalse("no answer is not fast");
        SvoRayAutoServer.IsClearlyFaster(50, -1, firstRound: false).Should().BeFalse("handled as a dead server, not a gain");
    }

    #endregion Decide

    #region Initial choice and the selector

    [Test]
    public void InitialChoice_ShouldTakeTheFastestKnownElseTheFirst()
    {
        var candidates = new List<ProfileItem> { Vless("a"), Vless("b"), Vless("c") };

        SvoRayAutoServer.InitialChoice(candidates, id => id switch { "b" => 150, "c" => 80, _ => 0 }).Should().Be("c");
        SvoRayAutoServer.InitialChoice(candidates, _ => -1).Should().Be("a");
        SvoRayAutoServer.InitialChoice([], _ => 0).Should().BeNull();
    }

    [Test]
    public void SelectedRow_ShouldShowTheAutoRowWhileItIsOn()
    {
        var auto = new SimpleServerItem { Kind = ESimpleServerItemKind.Auto, ID = SvoRayAutoServer.RowId(Sub), SubId = Sub };
        var server = new SimpleServerItem { Kind = ESimpleServerItemKind.Server, ID = "a", SubId = Sub };
        var standalone = new SimpleServerItem { Kind = ESimpleServerItemKind.Server, ID = "warp" };
        var rows = new List<SimpleServerItem> { auto, server, standalone };

        SvoRayAutoServer.SelectedRow(rows, "a", _ => true).Should().BeSameAs(auto);
        SvoRayAutoServer.SelectedRow(rows, "a", _ => false).Should().BeSameAs(server);
        SvoRayAutoServer.SelectedRow(rows, "warp", _ => true).Should().BeSameAs(standalone, "a server of no subscription has no automatic row");
        SvoRayAutoServer.SelectedRow(rows, "missing", _ => true).Should().BeNull();
    }

    [Test]
    public void SelectedRow_WithoutAnAutoRowShouldShowTheServer()
    {
        var server = new SimpleServerItem { Kind = ESimpleServerItemKind.Server, ID = "a", SubId = Sub };

        SvoRayAutoServer.SelectedRow([server], "a", _ => true).Should().BeSameAs(server);
    }

    #endregion Initial choice and the selector

    #region Probe batches

    [Test]
    public void ProbeBatches_ShouldSplitByCoreAndPageSize()
    {
        var servers = new List<ProfileItem> { Vless("x1"), Hysteria2("s1"), Vless("x2"), Vless("x3") };

        var batches = SvoRayAutoServerProbe.Batches(servers,
            p => p.ConfigType == EConfigType.Hysteria2 ? ECoreType.sing_box : ECoreType.Xray, pageSize: 2);

        batches.Select(b => b.Select(i => i.IndexId).ToList()).Should().BeEquivalentTo(
            new List<List<string?>> { new() { "x1", "x2" }, new() { "x3" }, new() { "s1" } },
            options => options.WithStrictOrdering());
        batches.SelectMany(b => b).Should().OnlyContain(i => i.Profile != null);
        batches[2][0].CoreType.Should().Be(ECoreType.sing_box);
    }

    #endregion Probe batches
}
