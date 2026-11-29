namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The short form of a log line on SvoRay's Log page: the time without today's date and without
/// fractions of a second, the date only for another day, and the kind of line for its colour.
/// </summary>
public class SvoRayLogLineTests
{
    private static readonly DateTime Today = new(2026, 11, 29, 10, 41, 0);

    [Test]
    public void Parse_ShouldShortenXraysStampForToday()
    {
        const string raw = "2026/11/29 10:40:43.703385 [Info] [1201] proxy/vless/outbound: tunneling request to tcp:example.com:443";

        var line = SvoRayLogLine.Parse(raw, Today);

        line.Time.Should().Be("10:40:43");
        line.Date.Should().BeEmpty();
        line.Message.Should().Be("[Info] [1201] proxy/vless/outbound: tunneling request to tcp:example.com:443");
        line.Kind.Should().Be(ESvoRayLogKind.Normal);
        line.Raw.Should().Be(raw);
    }

    [Test]
    public void Parse_ShouldKeepTheDateOfAnotherDay()
    {
        var line = SvoRayLogLine.Parse("2026/11/28 23:59:58.120554 [Info] started", Today);

        line.Date.Should().Be("2026-11-28");
        line.Time.Should().Be("23:59:58");
        line.Message.Should().Be("[Info] started");
    }

    [Test]
    [Arguments("2026.11.29 10:21:07 Starting the core")]
    [Arguments("2026-11-29 10:21:07 Starting the core")]
    [Arguments("+0300 2026-11-29 10:21:07 Starting the core")]
    public void Parse_ShouldReadTheStampsOfV2rayNAndSingbox(string raw)
    {
        var line = SvoRayLogLine.Parse(raw, Today);

        line.Time.Should().Be("10:21:07");
        line.Message.Should().Be("Starting the core");
    }

    [Test]
    [Arguments("2026/11/29 10:30:12.444123 [Error] [1215] proxy/vless/outbound: failed", ESvoRayLogKind.Error)]
    [Arguments("2026/11/29 10:24:00.100000 [Warning] [1203] app/dns: failed to lookup", ESvoRayLogKind.Warning)]
    [Arguments("+0300 2026-11-29 10:24:00 ERROR [1203 0ms] dns: exchange failed", ESvoRayLogKind.Error)]
    [Arguments("+0300 2026-11-29 10:24:00 FATAL start service: bind", ESvoRayLogKind.Error)]
    [Arguments("+0300 2026-11-29 10:24:00 WARN [1203 0ms] outbound: slow", ESvoRayLogKind.Warning)]
    [Arguments("+0300 2026-11-29 10:24:00 INFO [1203 0ms] inbound: accepted", ESvoRayLogKind.Normal)]
    [Arguments("[FreeTurn] relay: allocated a TURN relay", ESvoRayLogKind.FreeTurn)]
    [Arguments("2026/11/29 10:24:00 a message that mentions [Error] later on", ESvoRayLogKind.Normal)]
    public void Parse_ShouldTellTheKindOfLine(string raw, ESvoRayLogKind kind)
    {
        SvoRayLogLine.Parse(raw, Today).Kind.Should().Be(kind);
    }

    [Test]
    public void Parse_ShouldShowALineWithoutAStampAsItIs()
    {
        var line = SvoRayLogLine.Parse("----- Message cleared -----", Today);

        line.Time.Should().BeEmpty();
        line.Message.Should().Be("----- Message cleared -----");
    }

    [Test]
    public void Parse_ShouldDropColourCodes()
    {
        var line = SvoRayLogLine.Parse("+0300 2026-11-29 10:24:00 \u001b[31mERROR\u001b[0m dns: failed", Today);

        line.Message.Should().Be("ERROR dns: failed");
        line.Kind.Should().Be(ESvoRayLogKind.Error);
    }

    [Test]
    public void Parse_ShouldNotTakeAnImpossibleDateForAStamp()
    {
        var line = SvoRayLogLine.Parse("2026/13/45 10:24:00 text", Today);

        line.Time.Should().BeEmpty();
        line.Message.Should().Be("2026/13/45 10:24:00 text");
    }

    [Test]
    public void Repeats_ShouldMatchTheSameMessageAtAnotherTime()
    {
        var first = SvoRayLogLine.Parse("2026/11/29 10:24:00.100000 [Warning] app/dns: failed", Today);
        var again = SvoRayLogLine.Parse("2026/11/29 10:24:01.200000 [Warning] app/dns: failed", Today);
        var other = SvoRayLogLine.Parse("2026/11/29 10:24:02.300000 [Warning] app/dns: failed twice", Today);

        again.Repeats(first).Should().BeTrue();
        other.Repeats(again).Should().BeFalse();
        first.Repeats(null).Should().BeFalse();
    }
}
