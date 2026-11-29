namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The core log's lines kept while SvoRay's Log page is hidden: the page reads what it missed when
/// it shows again, and a reader that fell behind the buffer starts over from what is left.
/// </summary>
public class SvoRayLogBufferTests
{
    private static string Lines(params string[] lines) => string.Concat(lines.Select(l => l + Environment.NewLine));

    [Test]
    public void ReadFrom_ShouldGiveTheLinesAddedSinceTheLastRead()
    {
        var buffer = new SvoRayLogBuffer(10);
        buffer.Append("one" + Environment.NewLine);
        buffer.Append("two\r\nthree\n");

        var first = buffer.ReadFrom(0);
        first.Reset.Should().BeFalse();
        first.Count.Should().Be(3);
        first.Text.Should().Be(Lines("one", "two", "three"));

        buffer.Append("four");
        var next = buffer.ReadFrom(first.Next);
        next.Reset.Should().BeFalse();
        next.Text.Should().Be(Lines("four"));
        next.Next.Should().Be(4);

        var none = buffer.ReadFrom(next.Next);
        none.Reset.Should().BeFalse();
        none.Count.Should().Be(0);
        none.Text.Should().BeEmpty();
    }

    [Test]
    public void Append_ShouldKeepOnlyTheLatestLinesUpToTheCapacity()
    {
        var buffer = new SvoRayLogBuffer(3);
        for (var i = 1; i <= 5; i++)
        {
            buffer.Append($"line {i}\n");
        }

        buffer.Count.Should().Be(3);
        buffer.End.Should().Be(5);
        buffer.ReadAll().Text.Should().Be(Lines("line 3", "line 4", "line 5"));
    }

    [Test]
    public void ReadFrom_ShouldResetWithAllItHasWhenTheReaderMissedDroppedLines()
    {
        var buffer = new SvoRayLogBuffer(3);
        buffer.Append("a\n");
        var seen = buffer.ReadFrom(0).Next;

        // The page is hidden while more lines come than the buffer holds.
        buffer.Append("b\nc\nd\ne\n");

        var read = buffer.ReadFrom(seen);
        read.Reset.Should().BeTrue();
        read.Text.Should().Be(Lines("c", "d", "e"));
        read.Next.Should().Be(5);
    }

    [Test]
    public void ReadFrom_ShouldFollowOnWhenTheReaderMissedNothing()
    {
        var buffer = new SvoRayLogBuffer(3);
        buffer.Append("a\nb\n");
        var seen = buffer.ReadFrom(0).Next;
        buffer.Append("c\nd\n");

        // "a" dropped out, but the reader had it already: only what it lacks comes.
        var read = buffer.ReadFrom(seen);
        read.Reset.Should().BeFalse();
        read.Text.Should().Be(Lines("c", "d"));
    }

    [Test]
    public void Clear_ShouldForgetTheLinesAndKeepCounting()
    {
        var buffer = new SvoRayLogBuffer(10);
        buffer.Append("old\n");
        buffer.Clear().Should().Be(1);

        buffer.Count.Should().Be(0);
        buffer.End.Should().Be(1);
        buffer.ReadAll().Text.Should().BeEmpty();

        // The page that cleared reads on from End; another reader starts over with nothing old.
        buffer.Append("new\n");
        buffer.ReadFrom(1).Text.Should().Be(Lines("new"));
        var stale = buffer.ReadFrom(0);
        stale.Reset.Should().BeTrue();
        stale.Text.Should().Be(Lines("new"));
    }

    [Test]
    public void Append_ShouldIgnoreEmptyMessages()
    {
        var buffer = new SvoRayLogBuffer(10);
        buffer.Append(null);
        buffer.Append(string.Empty);

        buffer.End.Should().Be(0);
    }

    [Test]
    public void ReadFrom_ShouldResetForASequenceNumberItNeverGaveOut()
    {
        var buffer = new SvoRayLogBuffer(10);
        buffer.Append("a\n");

        var read = buffer.ReadFrom(42);
        read.Reset.Should().BeTrue();
        read.Text.Should().Be(Lines("a"));
    }

    [Test]
    public async Task Append_ShouldKeepEveryLineWhenMessagesComeFromSeveralThreads()
    {
        var buffer = new SvoRayLogBuffer(10_000);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                buffer.Append($"{t}:{i}\n");
            }
        })));

        buffer.Count.Should().Be(4000);
        buffer.ReadAll().Count.Should().Be(4000);
    }
}
