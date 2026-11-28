using ServiceLib.Tests.Fmt;

namespace ServiceLib.Tests.Services;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>Reading the FreeTurn client's log into what the panel shows.</summary>
public class SvoRayFreeTurnClientTests
{
    private static readonly SvoRayFreeTurnStatus Starting = new() { IndexId = "ft-1", Remarks = "Test" };

    [Test]
    public void ReadLogLine_AllocationUp_ShouldBeConnected()
    {
        var status = SvoRayFreeTurnClient.ReadLogLine(Starting with { LastError = "old" },
            "2026/11/28 12:00:00 [INFO] [STREAM 0] TURN allocation up: relayed=198.51.100.1:3478 server=198.51.100.2:3478");

        status.State.Should().Be(ESvoRayFreeTurnState.Connected);
        status.LastError.Should().BeNull();
    }

    [Test]
    public void ReadLogLine_ManualCaptcha_ShouldKeepTheLocalPage()
    {
        var status = SvoRayFreeTurnClient.ReadLogLine(Starting,
            "2026/11/28 12:00:00 [WARN] [Captcha] ACTION REQUIRED: manual captcha solving needed");
        status = SvoRayFreeTurnClient.ReadLogLine(status,
            "2026/11/28 12:00:00 [WARN] [Captcha] if the browser did not open, go to http://localhost:8765");

        status.State.Should().Be(ESvoRayFreeTurnState.WaitingForCaptcha);
        status.CaptchaUrl.Should().Be("http://localhost:8765");

        status = SvoRayFreeTurnClient.ReadLogLine(status, "2026/11/28 12:00:05 [INFO] [Captcha] received success token from browser (120 bytes)");
        status.State.Should().Be(ESvoRayFreeTurnState.Starting);
        status.CaptchaUrl.Should().BeNull();
    }

    [Test]
    public void ReadLogLine_RemoteAddressInACaptchaLine_ShouldNotBecomeTheCaptchaPage()
    {
        var status = SvoRayFreeTurnClient.ReadLogLine(Starting,
            "2026/11/28 12:00:00 [WARN] [Captcha] if the browser did not open, go to https://example.com/captcha");

        status.CaptchaUrl.Should().BeNull();
    }

    [Test]
    public void ReadLogLine_Error_ShouldKeepItsTextOnly()
    {
        var status = SvoRayFreeTurnClient.ReadLogLine(Starting, "2026/11/28 12:00:00 [ERROR] [STREAM 0] get TURN creds: call is over");

        status.State.Should().Be(ESvoRayFreeTurnState.Starting);
        status.LastError.Should().Be("[STREAM 0] get TURN creds: call is over");
    }

    [Test]
    public void ReadLogLine_OtherLines_ShouldChangeNothing()
    {
        SvoRayFreeTurnClient.ReadLogLine(Starting, "2026/11/28 12:00:00 [INFO] Client ID: laptop-01").Should().Be(Starting);
        SvoRayFreeTurnClient.ReadLogLine(Starting, null).Should().Be(Starting);
    }

    [Test]
    public void DescribeState_ShouldSayWhatIsMissingOrWhatTheClientDoes()
    {
        var profile = SvoRayFreeTurnFmt.Resolve(SvoRayFreeTurnFmtTests.Encode(SvoRayFreeTurnFmtTests.Payload()), out _)!;
        profile.IndexId = "ft-1";

        SvoRayFreeTurnSettings.DescribeState(profile, null).Should().Be(ResUI.SvoRayFreeTurnNeedsCallLink);

        profile.SetProtocolExtra(profile.GetProtocolExtra() with { FreeTurnCallLink = "https://vk.com/call/join/x" });
        SvoRayFreeTurnSettings.DescribeState(profile, null).Should().Be(ResUI.SvoRayFreeTurnStateIdle);
        SvoRayFreeTurnSettings.DescribeState(profile, Starting with { State = ESvoRayFreeTurnState.Connected, LastError = "x" })
            .Should().Be(ResUI.SvoRayFreeTurnStateConnected);
        SvoRayFreeTurnSettings.DescribeState(profile, Starting with { LastError = "call is over" })
            .Should().Contain("call is over");
        SvoRayFreeTurnSettings.DescribeClientId(profile).Should().Contain("laptop-01");
    }
}
