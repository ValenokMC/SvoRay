using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Models.Configs;
using ServiceLib.Services;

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
        var plan = SvoRayUpdateRelaunch.Plan(Marker(), New, Handover.AddSeconds(20), connectionRequested: true, ESvoRayMode.Tun, null);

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
        var plan = SvoRayUpdateRelaunch.Plan(Marker(mode: mode), New, Handover.AddSeconds(20), connectionRequested: false, mode, null);

        plan.Reconnect.Should().BeTrue();
    }

    [Test]
    public void Reconnect_OnlyForAConnectionThatWasOnAndInTheSameMode()
    {
        SvoRayUpdateRelaunch.Plan(Marker(connected: false), New, Handover.AddSeconds(20), false, ESvoRayMode.Tun, null)
            .Reconnect.Should().BeFalse("the VPN was off and stays off");
        SvoRayUpdateRelaunch.Plan(Marker(mode: ESvoRayMode.Tun), New, Handover.AddSeconds(20), false, ESvoRayMode.Proxy, null)
            .Reconnect.Should().BeFalse("the mode is not the one the connection was made in");
    }

    [Test]
    public void WindowOnScreen_ShouldStayOnScreen()
    {
        SvoRayUpdateRelaunch.Plan(Marker(hidden: false), New, Handover.AddSeconds(20), true, ESvoRayMode.Tun, null)
            .StartHidden.Should().BeFalse();
    }

    [Test]
    public void FailedInstall_StartedByTheWatcher_ShouldBeReportedAndStayInTheTray()
    {
        var plan = SvoRayUpdateRelaunch.Plan(Marker(), Old, Handover.AddMinutes(1), true, ESvoRayMode.Tun, installerExit: 5);

        plan.Outcome.Should().Be(ESvoRayRelaunchOutcome.NotUpdated);
        plan.StartHidden.Should().BeTrue();
    }

    [Test]
    public void FailedInstall_StartedByHand_ShouldShowTheWindow()
    {
        var plan = SvoRayUpdateRelaunch.Plan(Marker(), Old, Handover.AddMinutes(5), true, ESvoRayMode.Tun, installerExit: null);

        plan.Outcome.Should().Be(ESvoRayRelaunchOutcome.NotUpdated);
        plan.StartHidden.Should().BeFalse();
    }

    [Test]
    public void OldOrMissingMarker_ShouldBeAnOrdinaryStart()
    {
        SvoRayUpdateRelaunch.Plan(null, New, Handover, true, ESvoRayMode.Tun, null).Outcome.Should().Be(ESvoRayRelaunchOutcome.None);
        SvoRayUpdateRelaunch.Plan(Marker(), New, Handover + SvoRayUpdateRelaunch.MaxAge + TimeSpan.FromSeconds(1), false, ESvoRayMode.Tun, null)
            .Should().Be(new SvoRayRelaunchPlan(ESvoRayRelaunchOutcome.None, false, false, null));
        SvoRayUpdateRelaunch.Plan(Marker(), New, Handover.AddMinutes(-1), false, ESvoRayMode.Tun, null)
            .Outcome.Should().Be(ESvoRayRelaunchOutcome.None, "a marker from the future is not trusted");
        SvoRayUpdateRelaunch.Plan(new SvoRayUpdateRelaunchMarker { Version = "garbage", At = Handover.ToUnixTimeSeconds() }, New, Handover, false, ESvoRayMode.Tun, null)
            .Outcome.Should().Be(ESvoRayRelaunchOutcome.None);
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

    [Test]
    public void InstallerExit_ShouldBeReadFromTheCommandLine()
    {
        SvoRayUpdateRelaunch.ParseInstallerExit(["--update-exit=0"]).Should().Be(0);
        SvoRayUpdateRelaunch.ParseInstallerExit(["--autostart", "--UPDATE-EXIT=7"]).Should().Be(7);
        SvoRayUpdateRelaunch.ParseInstallerExit(["--update-exit=-1"]).Should().Be(-1);
        SvoRayUpdateRelaunch.ParseInstallerExit(["--update-exit=x"]).Should().BeNull();
        SvoRayUpdateRelaunch.ParseInstallerExit(["--autostart"]).Should().BeNull();
        SvoRayUpdateRelaunch.ParseInstallerExit(null).Should().BeNull();
    }

    // --- the watcher's script ---

    [Test]
    public void WatcherScript_ShouldWaitForThatInstallerAndStartSvoRayWithItsExitCode()
    {
        var script = SvoRayUpdateWatcher.BuildScript(4242, 133_000_000_000_000_000, @"C:\Program Files\SvoRay\SvoRay.exe");

        script.Should().Contain("GetProcessById(4242)");
        script.Should().Contain("-ne 133000000000000000");
        script.Should().Contain(@"$exe = 'C:\Program Files\SvoRay\SvoRay.exe'");
        script.Should().Contain("GetProcessesByName('SvoRay')");
        script.Should().Contain($"'{SvoRayUpdateRelaunch.InstallerExitArg}' + $code");
        // One line, no double quotes: it goes through the command line as a single argument.
        script.Should().NotContain("\n").And.NotContain("\"");
    }

    [Test]
    public void WatcherScript_ShouldUseNoCmdlets()
    {
        var script = SvoRayUpdateWatcher.BuildScript(1, 1, @"C:\Program Files\SvoRay\SvoRay.exe");

        // A cmdlet would load a module, and a module path the user can write to would run code elevated.
        foreach (var cmdlet in new[] { "Get-", "Start-", "Wait-", "Stop-", "Set-", "Where-Object", "ForEach-Object", "Import-" })
        {
            script.Should().NotContain(cmdlet);
        }
    }

    [Test]
    public void Quote_ShouldDoubleEveryKindOfSingleQuote()
    {
        SvoRayUpdateWatcher.Quote(@"C:\it's").Should().Be(@"'C:\it''s'");
        SvoRayUpdateWatcher.Quote("a\u2019b").Should().Be("'a\u2019\u2019b'");
        SvoRayUpdateWatcher.Quote("a\u2018\u201A\u201Bb").Should().Be("'a\u2018\u2018\u201A\u201A\u201B\u201Bb'");
        SvoRayUpdateWatcher.Quote("$env:x").Should().Be("'$env:x'");
    }
}
