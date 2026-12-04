namespace ServiceLib.Tests.Services;

using AwesomeAssertions;
using ServiceLib.Services;

public class SvoRayCoreSupervisionTests
{
    private static readonly DateTime T0 = new(2026, 12, 5, 3, 0, 0, DateTimeKind.Utc);

    [Test]
    public void RestartPolicy_ShouldGrowThePauseAndStopAfterFiveAttempts()
    {
        var policy = new SvoRayCoreRestartPolicy();

        policy.NextAttempt(T0).Should().Be(TimeSpan.FromSeconds(2));
        policy.NextAttempt(T0.AddSeconds(5)).Should().Be(TimeSpan.FromSeconds(5));
        policy.NextAttempt(T0.AddSeconds(15)).Should().Be(TimeSpan.FromSeconds(15));
        policy.NextAttempt(T0.AddSeconds(40)).Should().Be(TimeSpan.FromSeconds(60));
        policy.NextAttempt(T0.AddSeconds(120)).Should().Be(TimeSpan.FromSeconds(60));
        policy.NextAttempt(T0.AddSeconds(200)).Should().BeNull();
    }

    [Test]
    public void RestartPolicy_ShouldForgetAttemptsOutsideTheWindow()
    {
        var policy = new SvoRayCoreRestartPolicy();
        for (var i = 0; i < SvoRayCoreRestartPolicy.MaxAttempts; i++)
        {
            policy.NextAttempt(T0);
        }
        policy.NextAttempt(T0.AddMinutes(9)).Should().BeNull();

        policy.NextAttempt(T0.AddMinutes(10)).Should().Be(TimeSpan.FromSeconds(2));
    }

    [Test]
    public void RestartPolicy_ShouldStartOverAfterAHealthyMinute()
    {
        var policy = new SvoRayCoreRestartPolicy();
        policy.NextAttempt(T0);
        policy.NextAttempt(T0);

        policy.ReportRunning(TimeSpan.FromSeconds(59));
        policy.Attempts.Should().Be(2);
        policy.ReportRunning(TimeSpan.FromSeconds(60));
        policy.Attempts.Should().Be(0);
        policy.NextAttempt(T0.AddMinutes(2)).Should().Be(TimeSpan.FromSeconds(2));
    }

    [Test]
    public void Classify_ShouldPickTheMostSpecificCause()
    {
        SvoRayStartError.Classify(coreFileMissing: true, portHeldByOther: true, tunMode: true).Should().Be(ESvoRayStartFailure.CoreMissing);
        SvoRayStartError.Classify(false, portHeldByOther: true, tunMode: true).Should().Be(ESvoRayStartFailure.PortInUse);
        SvoRayStartError.Classify(false, false, tunMode: true).Should().Be(ESvoRayStartFailure.TunAdapter);
        SvoRayStartError.Classify(false, false, tunMode: false).Should().Be(ESvoRayStartFailure.Unknown);
    }

    [Test]
    public void TextFor_ShouldNameThePortHolderAndTheAntivirus()
    {
        SvoRayStartError.TextFor(ESvoRayStartFailure.PortInUse, 10808, "chrome").Should().Contain("10808").And.Contain("chrome");
        SvoRayStartError.TextFor(ESvoRayStartFailure.PortInUse, 10808, null).Should().Contain("10808");
        SvoRayStartError.TextFor(ESvoRayStartFailure.CoreMissing, 10808, null).Should().NotBe(
            SvoRayStartError.TextFor(ESvoRayStartFailure.Unknown, 10808, null));
        SvoRayStartError.TextFor(ESvoRayStartFailure.TunAdapter, 10808, null).Should().NotBeNullOrEmpty();
    }

    [Test]
    public void ParseListeningPid_ShouldFindTheListenerOfThePort()
    {
        const string output = """
              Proto  Local Address          Foreign Address        State           PID
              TCP    127.0.0.1:10808        0.0.0.0:0              LISTENING       4242
              TCP    127.0.0.1:108080       0.0.0.0:0              LISTENING       7
              TCP    127.0.0.1:10808        127.0.0.1:50000        ESTABLISHED     4242
            """;

        SvoRayStartError.ParseListeningPid(output, 10808).Should().Be(4242);
        SvoRayStartError.ParseListeningPid(output, 9999).Should().BeNull();
    }
}
