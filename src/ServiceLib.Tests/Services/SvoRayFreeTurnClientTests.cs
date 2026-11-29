using System.Collections;
using ServiceLib.Tests.Fmt;

namespace ServiceLib.Tests.Services;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>The FreeTurn client: reading its log, its restarts, its environment and its rights.</summary>
public class SvoRayFreeTurnClientTests
{
    private static readonly SvoRayFreeTurnStatus Starting = new() { Key = "link|call", Remarks = "Test" };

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
        status.CaptchaUrl.Should().Be("http://localhost:8765/", "rebuilt from the port alone");

        status = SvoRayFreeTurnClient.ReadLogLine(status, "2026/11/28 12:00:05 [INFO] [Captcha] received success token from browser (120 bytes)");
        status.State.Should().Be(ESvoRayFreeTurnState.Starting);
        status.CaptchaUrl.Should().BeNull();
    }

    [Test]
    public void ReadLogLine_BrowserPow_ShouldWaitButOfferNoPage()
    {
        var status = SvoRayFreeTurnClient.ReadLogLine(Starting,
            "2026/11/28 12:00:00 [INFO] [Captcha PoW capture] waiting for browser PoW computation at http://localhost:8765/pow");

        status.State.Should().Be(ESvoRayFreeTurnState.WaitingForCaptcha);
        status.CaptchaUrl.Should().BeNull("only the bare local page is ever opened");
    }

    [Test]
    [Arguments("https://example.com/captcha")]
    [Arguments("http://localhost:8765,/e,C:\\Windows")]
    [Arguments("http://localhost:8765/?x=1")]
    [Arguments("http://[::1]:8765")]
    [Arguments("http://localhost:99999")]
    [Arguments("http://localhost:9000")]
    public void ReadLogLine_AnythingButTheBareLocalPage_ShouldOfferNoPage(string url)
    {
        var status = SvoRayFreeTurnClient.ReadLogLine(Starting,
            $"2026/11/28 12:00:00 [WARN] [Captcha] if the browser did not open, go to {url}");

        status.State.Should().Be(ESvoRayFreeTurnState.WaitingForCaptcha);
        status.CaptchaUrl.Should().BeNull();
    }

    [Test]
    [Arguments("http://localhost:8765", 8765)]
    [Arguments("http://127.0.0.1:8765/", 8765)]
    public void CaptchaPort_BareLocalPage_ShouldGiveItsPort(string url, int port)
    {
        SvoRayFreeTurnClient.CaptchaPort(url).Should().Be(port);
        SvoRayFreeTurnClient.CaptchaPageUrl.Should().Be($"http://localhost:{SvoRayFreeTurnClient.CaptchaPagePort}/");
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
    public void RestartDelay_ShouldGrowAndGiveUpAfterTheLimit()
    {
        SvoRayFreeTurnClient.RestartDelay(0).Should().Be(TimeSpan.FromSeconds(2));
        SvoRayFreeTurnClient.RestartDelay(SvoRayFreeTurnClient.MaxFailures - 1).Should().NotBeNull();
        SvoRayFreeTurnClient.RestartDelay(SvoRayFreeTurnClient.MaxFailures).Should().BeNull(
            "an ended call or a revoked Client ID must not mean VK logins all day");
    }

    [Test]
    public void BuildEnvironment_ShouldLeaveNoProgramToOpenABrowserWith()
    {
        const string Folder = @"C:\Program Files\SvoRay\bin\freeturn";
        var current = new Hashtable
        {
            ["Path"] = @"C:\Windows\System32;C:\Windows",
            ["SystemRoot"] = @"C:\Windows",
            ["APPDATA"] = @"C:\Users\u\AppData\Roaming",
        };

        var environment = SvoRayFreeTurnClient.BuildEnvironment(current, Folder);

        environment["PATH"].Should().Be(Folder);
        environment.Should().HaveCount(3, "one PATH, whatever its case was");
        environment["SystemRoot"].Should().Be(@"C:\Windows", "Go's network stack needs it");
        environment["APPDATA"].Should().Be(@"C:\Users\u\AppData\Roaming", "the client keeps its state there");
    }

    [Test]
    [Arguments("-peer=203.0.113.10:56000", "-peer=203.0.113.10:56000")]
    [Arguments("a b", "\"a b\"")]
    [Arguments("", "\"\"")]
    [Arguments("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [Arguments(@"C:\Program Files\x\", @"""C:\Program Files\x\\""")]
    public void AppendArgument_ShouldQuoteAsWindowsProgramsReadItBack(string argument, string expected)
    {
        var commandLine = new StringBuilder();
        SvoRayLimitedProcess.AppendArgument(commandLine, argument);

        commandLine.ToString().Should().Be(expected);
    }

    [Test]
    public async Task LimitedProcess_ShouldRunWithoutAdministratorRights()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Tokens and integrity levels exist on Windows only.");
        // Runs unelevated too (the restricted token is then the caller's rights already); elevated,
        // as on the CI runner, it also proves the integrity level and the group really drop.

        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var whoami = Path.Combine(system, "whoami.exe");
        var environment = SvoRayFreeTurnClient.BuildEnvironment(Environment.GetEnvironmentVariables(), system);
#pragma warning disable CA1416 // guarded by Skip.Unless above
        using var limited = SvoRayLimitedProcess.Start(whoami, ["/groups", "/fo", "csv", "/nh"], system, environment);
        // Read from the token itself while the child is still suspended: flags and SIDs, no
        // localised text.
        var integrity = SvoRayLimitedProcess.ReadProcessIntegrity(limited.Handle);
        var groups = SvoRayLimitedProcess.ReadProcessGroups(limited.Handle);
        limited.Resume();
        var output = await limited.Output.ReadToEndAsync();
#pragma warning restore CA1416
        await limited.Process.WaitForExitAsync();

        integrity.Should().BeLessThanOrEqualTo(0x2000u, "the high integrity level is SvoRay's, not the client's");
        foreach (var privileged in new[] { "S-1-5-32-544", "S-1-5-32-551", "S-1-5-32-556", "S-1-5-32-547" })
        {
            groups.Where(g => g.Sid == privileged).Should().OnlyContain(
                g => (g.Attributes & SvoRayLimitedProcess.SeGroupEnabled) == 0
                     && (g.Attributes & SvoRayLimitedProcess.SeGroupUseForDenyOnly) != 0,
                $"{privileged} may only deny");
        }
        output.Should().Contain("S-1-5-32-545", "the child's output arrives through the pipes");
    }

    [Test]
    public void LimitedProcess_ShouldEndReadingWhenItsPipesAreClosed()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Named pipes and tokens are the Windows path.");

        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var environment = SvoRayFreeTurnClient.BuildEnvironment(Environment.GetEnvironmentVariables(), system);
#pragma warning disable CA1416 // guarded by Skip.Unless above
        var limited = SvoRayLimitedProcess.Start(Path.Combine(system, "whoami.exe"), [], system, environment);
        Task read = limited.Output.ReadLineAsync();
        // Never resumed: nothing is written, and closing must end the read rather than hang it.
        limited.Terminate();
        limited.Dispose();
#pragma warning restore CA1416

        var finished = Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5))).GetAwaiter().GetResult();
        finished.Should().BeSameAs(read);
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
        SvoRayFreeTurnSettings.DescribeState(profile, Starting with { State = ESvoRayFreeTurnState.Failed })
            .Should().StartWith(ResUI.SvoRayFreeTurnStateFailed);
        SvoRayFreeTurnSettings.DescribeClientId(profile).Should().Contain("laptop-01");
    }
}
