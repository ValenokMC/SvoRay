namespace ServiceLib.Tests.Manager;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class ProfileExManagerTests
{
    /// <summary>
    /// The auto-server probe stores every server's delay from parallel tasks. The queue of ids
    /// waiting to be saved used to be a plain Queue, whose Contains/Enqueue race threw
    /// ArgumentOutOfRangeException ("count") now and then.
    /// </summary>
    [Test]
    public void SetTestDelay_FromManyThreadsAtOnce_ShouldNotThrowAndShouldKeepEveryDelay()
    {
        var manager = new ProfileExManager();
        const int count = 4000;

        var act = () => Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 16 },
            i => manager.SetTestDelay($"server-{i}", i + 1));

        act.Should().NotThrow();
        manager.GetDelay("server-0").Should().Be(1);
        manager.GetDelay($"server-{count - 1}").Should().Be(count);
    }
}
