using ServiceLib.Handler;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// What a kill switch result means for the user. The rule under test: a kill switch that is
/// wanted and not working is never a quiet "VPN on".
/// </summary>
public class SvoRayKillSwitchGuardTests
{
    private static readonly SvoRayKillSwitchState Off = SvoRayKillSwitchState.Initial;

    [Test]
    public void NotWanted_IsOffAndSaysNothing()
    {
        var step = SvoRayKillSwitchGuard.Next(Off, wanted: false, applied: false, engaged: false);

        step.State.Health.Should().Be(ESvoRayKillSwitchHealth.Off);
        step.Report.Should().BeFalse();
        step.Recovered.Should().BeFalse();
    }

    [Test]
    public void WantedAndApplied_IsProtecting()
    {
        var step = SvoRayKillSwitchGuard.Next(Off, wanted: true, applied: true, engaged: true);

        step.State.Health.Should().Be(ESvoRayKillSwitchHealth.Protecting);
        step.State.IsProblem.Should().BeFalse();
        step.Report.Should().BeFalse();
    }

    [Test]
    public void WantedAndNoFilters_IsReportedAtOnce()
    {
        var step = SvoRayKillSwitchGuard.Next(Off, wanted: true, applied: false, engaged: false);

        step.State.Health.Should().Be(ESvoRayKillSwitchHealth.Failed);
        step.State.IsProblem.Should().BeTrue();
        step.Report.Should().BeTrue();
    }

    [Test]
    public void WantedAndFailed_NeverEndsQuiet_WhateverCameBefore()
    {
        foreach (var previous in AllStates())
        {
            foreach (var engaged in new[] { false, true })
            {
                var state = previous;
                var reported = false;
                // However many failures in a row: it stays a problem, and it is said at some point.
                for (var i = 0; i < SvoRayKillSwitchGuard.StaleFailuresBeforeReport + 2; i++)
                {
                    var step = SvoRayKillSwitchGuard.Next(state, wanted: true, applied: false, engaged);
                    step.State.IsProblem.Should().BeTrue($"after {previous} a failure is a problem");
                    step.State.Health.Should().NotBe(ESvoRayKillSwitchHealth.Protecting);
                    reported |= step.Report || state.Reported;
                    state = step.State;
                }
                reported.Should().BeTrue($"a failure after {previous} (engaged {engaged}) must reach the user");
                state.Reported.Should().BeTrue();
            }
        }
    }

    [Test]
    public void RepeatedFailure_IsReportedOnce()
    {
        var state = Off;
        var reports = 0;
        for (var i = 0; i < 20; i++)
        {
            var step = SvoRayKillSwitchGuard.Next(state, wanted: true, applied: false, engaged: false);
            reports += step.Report ? 1 : 0;
            state = step.State;
        }

        reports.Should().Be(1);
        state.Failures.Should().Be(20);
    }

    [Test]
    public void StaleFilters_AreReportedOnlyAfterSeveralTicks_AndOnce()
    {
        var state = SvoRayKillSwitchGuard.Next(Off, wanted: true, applied: true, engaged: true).State;
        var reportedAt = new List<int>();
        for (var tick = 1; tick <= 10; tick++)
        {
            var step = SvoRayKillSwitchGuard.Next(state, wanted: true, applied: false, engaged: true);
            step.State.Health.Should().Be(ESvoRayKillSwitchHealth.Stale);
            if (step.Report)
            {
                reportedAt.Add(tick);
            }
            state = step.State;
        }

        reportedAt.Should().Equal(SvoRayKillSwitchGuard.StaleFailuresBeforeReport);
        SvoRayKillSwitchGuard.StaleFailuresBeforeReport.Should().BeInRange(2, 3);
    }

    [Test]
    public void Recovery_ClearsTheError_AndSaysSoWhenItHadBeenReported()
    {
        var failed = SvoRayKillSwitchGuard.Next(Off, wanted: true, applied: false, engaged: false).State;

        var step = SvoRayKillSwitchGuard.Next(failed, wanted: true, applied: true, engaged: true);

        step.State.Should().Be(new SvoRayKillSwitchState(ESvoRayKillSwitchHealth.Protecting, 0, false));
        step.Recovered.Should().BeTrue();
        step.Report.Should().BeFalse();
    }

    [Test]
    public void Recovery_FromAnUnreportedHiccup_IsQuiet()
    {
        var protecting = SvoRayKillSwitchGuard.Next(Off, wanted: true, applied: true, engaged: true).State;
        var hiccup = SvoRayKillSwitchGuard.Next(protecting, wanted: true, applied: false, engaged: true).State;

        var step = SvoRayKillSwitchGuard.Next(hiccup, wanted: true, applied: true, engaged: true);

        step.State.Health.Should().Be(ESvoRayKillSwitchHealth.Protecting);
        step.Recovered.Should().BeFalse();
    }

    [Test]
    public void AFailureAfterRecovery_IsReportedAgain()
    {
        var state = SvoRayKillSwitchGuard.Next(Off, wanted: true, applied: false, engaged: false).State;
        state = SvoRayKillSwitchGuard.Next(state, wanted: true, applied: true, engaged: true).State;

        SvoRayKillSwitchGuard.Next(state, wanted: true, applied: false, engaged: false).Report.Should().BeTrue();
    }

    [Test]
    public void Disconnecting_ClearsTheError()
    {
        var failed = SvoRayKillSwitchGuard.Next(Off, wanted: true, applied: false, engaged: false).State;

        var step = SvoRayKillSwitchGuard.Next(failed, wanted: false, applied: false, engaged: false);

        step.State.Should().Be(Off);
    }

    [Test]
    public void Acknowledged_FailureStaysMarkedButIsNotShownAgain()
    {
        // "Connect without Kill Switch": the user has just read the error.
        var previous = SvoRayKillSwitchGuard.Acknowledge(Off);

        var step = SvoRayKillSwitchGuard.Next(previous, wanted: true, applied: false, engaged: false);

        step.Report.Should().BeFalse();
        step.State.Health.Should().Be(ESvoRayKillSwitchHealth.Failed);
        step.State.IsProblem.Should().BeTrue();

        // And when it does go up later, the user hears about it.
        SvoRayKillSwitchGuard.Next(step.State, wanted: true, applied: true, engaged: true).Recovered.Should().BeTrue();
    }

    [Test]
    public void MayConnect_RefusesOnlyAUserStartWithoutFilters()
    {
        SvoRayKillSwitchGuard.MayConnect(killSwitchOn: true, engaged: false, ESvoRayConnectStart.User).Should().BeFalse();

        SvoRayKillSwitchGuard.MayConnect(killSwitchOn: true, engaged: true, ESvoRayConnectStart.User).Should().BeTrue();
        SvoRayKillSwitchGuard.MayConnect(killSwitchOn: false, engaged: false, ESvoRayConnectStart.User).Should().BeTrue();
        SvoRayKillSwitchGuard.MayConnect(killSwitchOn: true, engaged: false, ESvoRayConnectStart.UserWithoutKillSwitch).Should().BeTrue();
        SvoRayKillSwitchGuard.MayConnect(killSwitchOn: true, engaged: false, ESvoRayConnectStart.Unattended).Should().BeTrue();
    }

    private static IEnumerable<SvoRayKillSwitchState> AllStates()
    {
        foreach (var health in Enum.GetValues<ESvoRayKillSwitchHealth>())
        {
            foreach (var reported in new[] { false, true })
            {
                foreach (var failures in new[] { 0, 1, 5 })
                {
                    yield return new SvoRayKillSwitchState(health, failures, reported);
                }
            }
        }
    }
}
