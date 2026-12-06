using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Models.Configs;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayUpdateRelaunchTests
{
    private static readonly DateTimeOffset Handover = new(2026, 12, 6, 3, 0, 0, TimeSpan.Zero);
    private static readonly Version Old = new(0, 8, 1, 0);
    private static readonly Version New = new(0, 8, 2, 0);

    private static SvoRayUpdateRelaunchMarker Marker(bool hidden = true, bool connected = true, ESvoRayMode mode = ESvoRayMode.Tun, bool automatic = true)
        => SvoRayUpdateRelaunch.CreateMarker(new Version(0, 8, 2), Handover, hidden, connected, mode, automatic);

    [Test]
    public void Updated_ShouldComeBackInTheTrayWithTheConnectionItHad()
    {
        // The switches survived in the config, so the ordinary start reconnects: no second connect.
        var plan = SvoRayUpdateRelaunch.Plan(Marker(), New, Handover.AddSeconds(20), connectionRequested: true, ESvoRayMode.Tun);

        plan.Outcome.Should().Be(ESvoRayRelaunchOutcome.Updated);
        plan.StartHidden.Should().BeTrue();
        plan.Reconnect.Should().BeFalse();
        plan.Target.Should().Be(new Version(0, 8, 2));
    }

    [Test]
    [Arguments(ESvoRayMode.Tun)]
    [Arguments(ESvoRayMode.Proxy)]
    public void Updated_ShouldReconnectWhenTheSwitchesWereLost(ESvoRayMode mode)
    {
        var plan = SvoRayUpdateRelaunch.Plan(Marker(mode: mode), New, Handover.AddSeconds(20), connectionRequested: false, mode);

        plan.Reconnect.Should().BeTrue();
    }

    [Test]
    public void Reconnect_OnlyForAConnectionThatWasOnAndInTheSameMode()
    {
        SvoRayUpdateRelaunch.Plan(Marker(connected: false), New, Handover.AddSeconds(20), false, ESvoRayMode.Tun)
            .Reconnect.Should().BeFalse("the VPN was off and stays off");
        SvoRayUpdateRelaunch.Plan(Marker(mode: ESvoRayMode.Tun), New, Handover.AddSeconds(20), false, ESvoRayMode.Proxy)
            .Reconnect.Should().BeFalse("the mode is not the one the connection was made in");
    }

    [Test]
    public void WindowOnScreen_ShouldStayOnScreen()
    {
        SvoRayUpdateRelaunch.Plan(Marker(hidden: false), New, Handover.AddSeconds(20), true, ESvoRayMode.Tun)
            .StartHidden.Should().BeFalse();
    }

    [Test]
    public void FailedInstall_ShouldBeReportedAndStartAsAnyStart()
    {
        // Nothing starts the old build after a failed install: the user or the logon task does,
        // whenever that is, and the window shows as on any such start.
        foreach (var later in new[] { TimeSpan.FromMinutes(5), TimeSpan.FromHours(9) })
        {
            var plan = SvoRayUpdateRelaunch.Plan(Marker(), Old, Handover + later, false, ESvoRayMode.Tun);

            plan.Outcome.Should().Be(ESvoRayRelaunchOutcome.NotUpdated);
            plan.StartHidden.Should().BeFalse();
            plan.Reconnect.Should().BeFalse();
            plan.Target.Should().Be(new Version(0, 8, 2));
        }
    }

    [Test]
    public void OldOrFutureNote_ShouldReportOnlyNotShapeTheStart()
    {
        var late = SvoRayUpdateRelaunch.Plan(Marker(), New, Handover + SvoRayUpdateRelaunch.MaxAge + TimeSpan.FromSeconds(1), false, ESvoRayMode.Tun);
        late.Should().Be(new SvoRayRelaunchPlan(ESvoRayRelaunchOutcome.Updated, false, false, new Version(0, 8, 2)));

        var future = SvoRayUpdateRelaunch.Plan(Marker(), New, Handover.AddMinutes(-1), false, ESvoRayMode.Tun);
        future.StartHidden.Should().BeFalse("a note from the future is not trusted");
        future.Reconnect.Should().BeFalse();
    }

    [Test]
    public void MissingOrBrokenNote_ShouldBeAnOrdinaryStart()
    {
        var none = new SvoRayRelaunchPlan(ESvoRayRelaunchOutcome.None, false, false, null);
        SvoRayUpdateRelaunch.Plan(null, New, Handover, true, ESvoRayMode.Tun).Should().Be(none);
        SvoRayUpdateRelaunch.Plan(new SvoRayUpdateRelaunchMarker { Version = "garbage", At = Handover.ToUnixTimeSeconds() }, New, Handover, false, ESvoRayMode.Tun)
            .Should().Be(none);
    }

    [Test]
    public void Marker_ShouldSurviveTheConfigFile()
    {
        var config = new Config { SvoRayItem = new SvoRayItem { UpdateRelaunch = Marker(mode: ESvoRayMode.Proxy, automatic: false) } };

        var read = JsonUtils.Deserialize<Config>(JsonUtils.Serialize(config))!.SvoRayItem.UpdateRelaunch!;

        read.Version.Should().Be("0.8.2");
        read.At.Should().Be(Handover.ToUnixTimeSeconds());
        read.Hidden.Should().BeTrue();
        read.Connected.Should().BeTrue();
        read.Mode.Should().Be(ESvoRayMode.Proxy);
        read.Automatic.Should().BeFalse();
    }
}
