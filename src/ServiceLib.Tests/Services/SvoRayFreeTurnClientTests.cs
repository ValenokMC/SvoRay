using System.Collections;
using System.Runtime.Versioning;
using ServiceLib.Tests.Fmt;

namespace ServiceLib.Tests.Services;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>The FreeTurn client: reading its log, its restarts, its environment and its rights.</summary>
// The limited launch is Windows-only, and so is SvoRay; the tests that start it also skip elsewhere.
[SupportedOSPlatform("windows")]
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
    public void ReadLogLine_TokenFromTheBrowser_ShouldLeaveTheCaptcha()
    {
        // What the client 4.2.1 logs once the manual captcha is solved.
        var waiting = Starting with { State = ESvoRayFreeTurnState.WaitingForCaptcha, CaptchaUrl = "http://localhost:8765/" };

        var status = SvoRayFreeTurnClient.ReadLogLine(waiting,
            "2026/11/30 13:26:55 [INFO] [session=s] [STREAM 1] [Captcha] Got token from browser");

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
    [Arguments("2026/11/29 10:00:00 [INFO] Client ID: 0123456789abcdef0123456789abcdef", "Client ID: <hidden>")]
    [Arguments("[INFO] vk link https://vk.com/call/join/AbCdEf-secret ok", "vk link <call link> ok")]
    [Arguments("[INFO] GET https://api.vk.com/method/calls.join?session_token=xyz&v=5 done", "GET https://api.vk.com/method/calls.join?<hidden> done")]
    [Arguments("[INFO] using obf-key=abc123def456 now", "using obf-key=<hidden> now")]
    [Arguments("[INFO] peer my-private-call-name joined", "peer <hidden> joined")]
    public void MaskLogLine_ShouldHideSecrets(string line, string expected)
    {
        var masked = SvoRayFreeTurnClient.MaskLogLine(line, ["my-private-call-name"]);

        masked.Should().EndWith(expected);
        masked.Should().NotContain("secret").And.NotContain("xyz").And.NotContain("abc123");
    }

    [Test]
    public void FormatLogLine_ShouldBeAFreeTurnLineWithTheClientsTimeOnTheLogPage()
    {
        var shown = SvoRayFreeTurnClient.FormatLogLine("2026/11/29 10:00:00 [INFO] Client ID: 0123456789abcdef0123456789abcdef", null);

        shown.Should().Be("2026/11/29 10:00:00 [FreeTurn] [INFO] Client ID: <hidden>");
        var parsed = SvoRayLogLine.Parse(shown, new DateTime(2026, 11, 29));
        parsed.Kind.Should().Be(ESvoRayLogKind.FreeTurn);
        parsed.Time.Should().Be("10:00:00");

        SvoRayFreeTurnClient.FormatLogLine("panic: no stamp", null).Should().Be("[FreeTurn] panic: no stamp");
    }

    [Test]
    public void MaskLogLine_PlainLine_ShouldStayAsItIs()
    {
        const string Line = "2026/11/29 10:00:00 [INFO] [STREAM 0] TURN allocation up: relayed=198.51.100.1:3478";

        SvoRayFreeTurnClient.MaskLogLine(Line, null).Should().Be(Line);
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
    public void RestartDelay_ShouldGrowThenBecomeLongButNeverStop()
    {
        SvoRayFreeTurnClient.RestartDelay(0).Should().Be(TimeSpan.FromSeconds(2));
        SvoRayFreeTurnClient.RestartDelay(SvoRayFreeTurnClient.MaxFailures - 1).Should().BeLessThanOrEqualTo(TimeSpan.FromMinutes(1));
        var max = SvoRayFreeTurnClient.MaxFailures;
        SvoRayFreeTurnClient.RestartDelay(max).Should().Be(TimeSpan.FromMinutes(1));
        SvoRayFreeTurnClient.RestartDelay(max + 1).Should().Be(TimeSpan.FromMinutes(2));
        SvoRayFreeTurnClient.RestartDelay(max + 2).Should().Be(TimeSpan.FromMinutes(5));
        SvoRayFreeTurnClient.RestartDelay(max + 50).Should().Be(TimeSpan.FromMinutes(10));
        SvoRayFreeTurnClient.RestartDelay(max, ESvoRayFreeTurnProblem.LinkInvalid).Should().Be(TimeSpan.FromMinutes(10),
            "an ended call must not mean VK logins all day");
    }

    // Lines in the shape of the client's Go log, one session: a dead call link, then a network failure.
    private const string DeadLinkLog = """
        2026/11/28 12:00:00 [INFO] Client ID: laptop-01
        2026/11/28 12:00:01 [ERROR] [STREAM 0] get TURN creds: call is over
        2026/11/28 12:00:03 [ERROR] [STREAM 1] get TURN creds: join conference: invalid link
        """;

    private const string NetworkLog = """
        2026/11/28 12:10:00 [INFO] Client ID: laptop-01
        2026/11/28 12:10:05 [ERROR] [STREAM 0] dial tcp: lookup vk.com: no such host
        2026/11/28 12:10:10 [ERROR] [STREAM 0] read udp 192.0.2.1:5000: i/o timeout
        """;

    private static ESvoRayFreeTurnProblem ProblemAfter(string log)
    {
        var status = Starting;
        foreach (var line in log.Split('\n'))
        {
            status = SvoRayFreeTurnClient.ReadLogLine(status, line.Trim());
        }
        return status.Problem;
    }

    [Test]
    public void ReadLogLine_TellsADeadLinkFromANetworkFailure()
    {
        ProblemAfter(DeadLinkLog).Should().Be(ESvoRayFreeTurnProblem.LinkInvalid);
        ProblemAfter(NetworkLog).Should().Be(ESvoRayFreeTurnProblem.Network);
        ProblemAfter(DeadLinkLog + "\n" + NetworkLog).Should().Be(ESvoRayFreeTurnProblem.LinkInvalid,
            "the link is the one the user can fix");
    }

    [Test]
    public void ReadLogLine_AllocationUp_ShouldClearTheProblem()
    {
        var failed = SvoRayFreeTurnClient.ReadLogLine(Starting, "2026/11/28 12:00:01 [ERROR] [STREAM 0] i/o timeout");
        var up = SvoRayFreeTurnClient.ReadLogLine(failed, "2026/11/28 12:00:09 [INFO] [STREAM 0] TURN allocation up");

        up.Problem.Should().Be(ESvoRayFreeTurnProblem.Unknown);
    }

    [Test]
    public void DescribeFailure_ShouldDifferByCause()
    {
        var link = SvoRayFreeTurnClient.DescribeFailure(ESvoRayFreeTurnProblem.LinkInvalid);
        var network = SvoRayFreeTurnClient.DescribeFailure(ESvoRayFreeTurnProblem.Network);

        link.Should().NotBe(network);
        link.Should().NotBe(SvoRayFreeTurnClient.DescribeFailure(ESvoRayFreeTurnProblem.Unknown));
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
        using var limited = SvoRayLimitedProcess.Start(whoami, ["/groups", "/fo", "csv", "/nh"], system, environment);
        // Read from the token itself while the child is still suspended: flags and SIDs, no
        // localised text.
        var integrity = SvoRayLimitedProcess.ReadProcessIntegrity(limited.Handle);
        var groups = SvoRayLimitedProcess.ReadProcessGroups(limited.Handle);
        limited.Resume();
        var output = await limited.Output.ReadToEndAsync();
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
        var limited = SvoRayLimitedProcess.Start(Path.Combine(system, "whoami.exe"), [], system, environment);
        Task read = limited.Output.ReadLineAsync();
        // Never resumed: nothing is written, and closing must end the read rather than hang it.
        limited.Terminate();
        limited.Dispose();

        var finished = Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5))).GetAwaiter().GetResult();
        finished.Should().BeSameAs(read);
    }

    [Test]
    public async Task LimitedProcess_ShouldNotWriteWhereOnlyAdministratorsMay()
    {
        // The FreeTurn client keeps its state next to its exe when it may write there, else in
        // %APPDATA%\free-turn-proxy. Installed under Program Files only administrators may write
        // to its folder; the limited child must not, so its state lands in the user's profile.
        Skip.Unless(OperatingSystem.IsWindows(), "Tokens and ACLs are the Windows path.");

        var folder = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "freeturn-tests", $"admins-only-{Guid.NewGuid():N}"));
        folder.Create();
        var probe = Path.Combine(folder.FullName, "probe.txt");
        var adminsOnly = new System.Security.AccessControl.DirectorySecurity();
        adminsOnly.SetAccessRuleProtection(true, false);
        foreach (var (sid, rights) in new[]
                 {
                     (System.Security.Principal.WellKnownSidType.LocalSystemSid, System.Security.AccessControl.FileSystemRights.FullControl),
                     (System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid, System.Security.AccessControl.FileSystemRights.FullControl),
                     (System.Security.Principal.WellKnownSidType.BuiltinUsersSid, System.Security.AccessControl.FileSystemRights.ReadAndExecute),
                 })
        {
            adminsOnly.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                new System.Security.Principal.SecurityIdentifier(sid, null), rights,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
                System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
        }
        folder.SetAccessControl(adminsOnly);
        try
        {
            var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var environment = SvoRayFreeTurnClient.BuildEnvironment(Environment.GetEnvironmentVariables(), system);
            using var limited = SvoRayLimitedProcess.Start(Path.Combine(system, "cmd.exe"), ["/c", "echo", "x>probe.txt"], folder.FullName, environment);
            limited.Resume();
            // Not WaitForExitAsync: it also returns once the exit code is set, which is before Windows
            // closes the child's handle on its working folder, and the folder could not be deleted.
            // WaitForExit waits for the process itself to be gone.
            limited.Process.WaitForExit(TimeSpan.FromSeconds(30)).Should().BeTrue("cmd only echoes one line");

            File.Exists(probe).Should().BeFalse("the client must not be able to write into the program folder");
            if (Utils.IsAdministrator())
            {
                // Elevated (as on the CI runner) SvoRay itself may write there, so the check above means something.
                await File.WriteAllTextAsync(probe, "x");
                File.Exists(probe).Should().BeTrue();
            }
        }
        finally
        {
            // The owner may always rewrite the ACL, so the folder can be removed again.
            var open = new System.Security.AccessControl.DirectorySecurity();
            open.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User!, System.Security.AccessControl.FileSystemRights.FullControl,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
                System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
            folder.SetAccessControl(open);
            folder.Delete(true);
        }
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

    private const string CaptchaLine = "2026/11/28 12:00:00 [WARN] [Captcha] if the browser did not open, go to http://localhost:8765";

    [Test]
    public void ConfirmCaptchaPage_OurListener_ShouldOfferThePage()
    {
        var asked = 0;
        var next = SvoRayFreeTurnClient.ReadLogLine(Starting, CaptchaLine);

        var status = SvoRayFreeTurnClient.ConfirmCaptchaPage(Starting, next, () => { asked++; return true; });

        status.Should().Be(next);
        status.CaptchaUrl.Should().Be(SvoRayFreeTurnClient.CaptchaPageUrl);
        asked.Should().Be(1);
    }

    [Test]
    public void ConfirmCaptchaPage_ForeignListener_ShouldOfferNoPage()
    {
        var next = SvoRayFreeTurnClient.ReadLogLine(Starting, CaptchaLine);

        var status = SvoRayFreeTurnClient.ConfirmCaptchaPage(Starting, next, () => false);

        status.State.Should().Be(ESvoRayFreeTurnState.WaitingForCaptcha);
        status.CaptchaUrl.Should().BeNull("another program on the port would get what the user types");
        status.LastError.Should().Be(string.Format(ResUI.SvoRayFreeTurnCaptchaPortTaken, SvoRayFreeTurnClient.CaptchaPagePort));
    }

    [Test]
    public void ConfirmCaptchaPage_NoNewPage_ShouldNotLook()
    {
        var waiting = Starting with { State = ESvoRayFreeTurnState.WaitingForCaptcha, CaptchaUrl = SvoRayFreeTurnClient.CaptchaPageUrl };
        Func<bool> fail = () => throw new InvalidOperationException("looked");

        SvoRayFreeTurnClient.ConfirmCaptchaPage(Starting, Starting with { LastError = "x" }, fail).LastError.Should().Be("x");
        SvoRayFreeTurnClient.ConfirmCaptchaPage(waiting, waiting with { LastError = "y" }, fail).CaptchaUrl
            .Should().Be(SvoRayFreeTurnClient.CaptchaPageUrl, "a page already confirmed stays");
    }

    [Test]
    public void IsCaptchaPageOf_NoProcess_ShouldBeFalse()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "The owner of a port is read on Windows only.");

        SvoRayFreeTurnClient.IsCaptchaPageOf(null).Should().BeFalse();
    }
}
