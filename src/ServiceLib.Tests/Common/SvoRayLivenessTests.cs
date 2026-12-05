namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayLivenessTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Test]
    public void Record_ShouldTurnToNoResponseAfterTwoFailuresInARow()
    {
        var liveness = new SvoRayLiveness();

        liveness.Record(true).Should().BeTrue();
        liveness.State.Should().Be(ESvoRayLivenessState.Alive);

        liveness.Record(false).Should().BeFalse("one failure is noise");
        liveness.State.Should().Be(ESvoRayLivenessState.Alive);

        liveness.Record(false).Should().BeTrue();
        liveness.State.Should().Be(ESvoRayLivenessState.NoResponse);
        liveness.Failures.Should().Be(2);
    }

    [Test]
    public void Record_ShouldNotCountFailuresThatAnAnswerSeparates()
    {
        var liveness = new SvoRayLiveness();

        liveness.Record(false);
        liveness.Record(true);
        liveness.Record(false);

        liveness.State.Should().Be(ESvoRayLivenessState.Alive);
    }

    [Test]
    public void Record_ShouldClearTheStateWhenTheServerAnswersAgain()
    {
        var liveness = new SvoRayLiveness();
        liveness.Record(false);
        liveness.Record(false);
        liveness.Record(false);
        liveness.State.Should().Be(ESvoRayLivenessState.NoResponse);

        liveness.Record(true).Should().BeTrue();

        liveness.State.Should().Be(ESvoRayLivenessState.Alive);
        liveness.Failures.Should().Be(0);
    }

    [Test]
    public void Reset_ShouldForgetEverything()
    {
        var liveness = new SvoRayLiveness();
        liveness.Record(false);
        liveness.Record(false);

        liveness.Reset();

        liveness.State.Should().Be(ESvoRayLivenessState.Unknown);
        liveness.Failures.Should().Be(0);
    }

    [Test]
    public void ShouldRunDeadRound_ShouldNeverMoveAServerWithoutTheAutomaticChoice()
    {
        // However long the server stays silent, a subscription without Auto only gets the notice.
        for (var failures = 0; failures < 50; failures++)
        {
            SvoRayAutoServer.ShouldRunDeadRound(false, failures, 0, null, Now, true).Should().BeFalse();
        }
    }

    [Test]
    public void ShouldRunDeadRound_ShouldNeedTwoFailuresWithTheAutomaticChoice()
    {
        SvoRayAutoServer.ShouldRunDeadRound(true, 1, 0, null, Now, true).Should().BeFalse();
        SvoRayAutoServer.ShouldRunDeadRound(true, 2, 0, null, Now, true).Should().BeTrue();
    }

    [Test]
    public void ShouldRunDeadRound_ShouldWaitOutTheBackoffAndSkipWithoutAGateway()
    {
        SvoRayAutoServer.ShouldRunDeadRound(true, 2, 1, Now.AddMinutes(-1), Now, true).Should().BeFalse();
        SvoRayAutoServer.ShouldRunDeadRound(true, 2, 1, Now.AddMinutes(-2), Now, true).Should().BeTrue();
        SvoRayAutoServer.ShouldRunDeadRound(true, 2, 0, null, Now, false).Should().BeFalse();
    }

    [Test]
    public void MayMove_ShouldHoldAMoveAwayFromADeadServerUntilTwoFailures()
    {
        var dead = new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "b", 50, -1, ESvoRayAutoReason.CurrentDead);

        SvoRayAutoServer.MayMove(dead, 1, null, Now, out var why).Should().BeFalse();
        why.Should().NotBeNullOrEmpty();
        SvoRayAutoServer.MayMove(dead, 2, null, Now, out why).Should().BeTrue();
        why.Should().BeNull();
    }

    [Test]
    public void MayMove_ShouldKeepAMinimumTimeBetweenAutomaticMoves()
    {
        var faster = new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "b", 50, 200, ESvoRayAutoReason.Faster);
        var dead = new SvoRayAutoChoice(ESvoRayAutoDecision.Switch, "b", 50, -1, ESvoRayAutoReason.CurrentDead);

        SvoRayAutoServer.MayMove(faster, 0, Now.AddMinutes(-9), Now, out _).Should().BeFalse();
        SvoRayAutoServer.MayMove(faster, 0, Now.AddMinutes(-10), Now, out _).Should().BeTrue();
        SvoRayAutoServer.MayMove(faster, 0, null, Now, out _).Should().BeTrue();

        // A dead server is left sooner, but not at once after a move either.
        SvoRayAutoServer.MayMove(dead, 2, Now.AddMinutes(-1), Now, out _).Should().BeFalse();
        SvoRayAutoServer.MayMove(dead, 2, Now.AddMinutes(-2), Now, out _).Should().BeTrue();
    }

    [Test]
    public void MayMove_ShouldAlwaysAllowWhatIsNotAMove()
    {
        var keep = new SvoRayAutoChoice(ESvoRayAutoDecision.Keep, "a", 100, 100, ESvoRayAutoReason.AlreadyFastest);

        SvoRayAutoServer.MayMove(keep, 0, Now, Now, out var why).Should().BeTrue();
        why.Should().BeNull();
    }

    [Test]
    public void DelayAfter_ShouldBackOffTwoFourEightFifteenMinutes()
    {
        SvoRayProbeBackoff.DelayAfter(0).Should().Be(TimeSpan.Zero);
        SvoRayProbeBackoff.DelayAfter(1).Should().Be(TimeSpan.FromMinutes(2));
        SvoRayProbeBackoff.DelayAfter(2).Should().Be(TimeSpan.FromMinutes(4));
        SvoRayProbeBackoff.DelayAfter(3).Should().Be(TimeSpan.FromMinutes(8));
        SvoRayProbeBackoff.DelayAfter(4).Should().Be(TimeSpan.FromMinutes(15));
        SvoRayProbeBackoff.DelayAfter(40).Should().Be(TimeSpan.FromMinutes(15));
    }

    [Test]
    public void IsDue_ShouldWaitForTheBackoffAndNeverProbeWithoutAGateway()
    {
        SvoRayProbeBackoff.IsDue(0, null, Now, true).Should().BeTrue();
        SvoRayProbeBackoff.IsDue(2, Now.AddMinutes(-3), Now, true).Should().BeFalse();
        SvoRayProbeBackoff.IsDue(2, Now.AddMinutes(-4), Now, true).Should().BeTrue();

        SvoRayProbeBackoff.IsDue(0, null, Now, false).Should().BeFalse();
        SvoRayProbeBackoff.IsDue(4, Now.AddHours(-5), Now, false).Should().BeFalse();
    }

    [Test]
    public void HintFor_ShouldSayNothingWhileTheServerAnswers()
    {
        SvoRayLiveness.HintFor(ESvoRayLivenessState.Alive, true, false).Should().Be(ESvoRayLivenessHint.None);
        SvoRayLiveness.HintFor(ESvoRayLivenessState.Unknown, true, false).Should().Be(ESvoRayLivenessHint.None);
    }

    [Test]
    public void HintFor_ShouldSuspectACaptivePortalOnlyWithAGatewayAndNoInternetPerWindows()
    {
        var down = ESvoRayLivenessState.NoResponse;

        SvoRayLiveness.HintFor(down, true, false).Should().Be(ESvoRayLivenessHint.CaptivePortal);
        SvoRayLiveness.HintFor(down, true, true).Should().Be(ESvoRayLivenessHint.NoResponse);
        SvoRayLiveness.HintFor(down, true, null).Should().Be(ESvoRayLivenessHint.NoResponse);
        SvoRayLiveness.HintFor(down, false, false).Should().Be(ESvoRayLivenessHint.NoResponse);
    }
}
