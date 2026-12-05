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

    // What free-turn-proxy 5.1.0 logs when VK turns the web session down: the warning of its VK
    // auth, the stream's fatal error, and the line it exits with. Its errors are joined Go errors,
    // so the code comes on a line of its own, without the date (cmd/client/main.go, vkauth).
    private const string SessionExpiredLog = """
        2026/12/05 12:00:00 [INFO] provider=vk
        2026/12/05 12:00:01 [WARN] [STREAM 1] [VK Auth] VK session rejected by login.vk.ru
        2026/12/05 12:00:01 [ERROR] [STREAM 1] Fatal provider error. Shutting down application.
        2026/12/05 12:00:01 [ERROR] сессия VK истекла или отклонена - обновите куки через VK_COOKIES или -vk-cookies-file: udprelay: fatal error: provider fatal: no streams alive
        VK_SESSION_EXPIRED (type="error" info="")
        """;

    private const string InvalidJoinLinkLog = """
        2026/12/05 12:00:00 [INFO] provider=vk
        2026/12/05 12:00:02 [ERROR] [STREAM 1] Fatal provider error. Shutting down application.
        2026/12/05 12:00:02 [ERROR] fatal: udprelay: fatal error: provider fatal: no streams alive
        INVALID_JOIN_LINK (code=9 msg=not found)
        """;

    private const string WorkspaceRejectedLog = """
        2026/12/05 12:00:00 [INFO] provider=vk-workspace
        2026/12/05 12:00:02 [ERROR] fatal: udprelay: fatal error: provider fatal: no streams alive
        VK WorkSpace: guest invitation rejected, status 404
        """;

    private static SvoRayFreeTurnStatus StatusAfter(string log, SvoRayFreeTurnStatus? from = null)
    {
        var status = from ?? Starting;
        foreach (var line in log.Split('\n'))
        {
            status = SvoRayFreeTurnClient.ReadLogLine(status, line.TrimEnd('\r'));
        }
        return status;
    }

    [Test]
    public void ReadLogLine_SessionTurnedDown_ShouldAskForANewSignIn()
    {
        var status = StatusAfter(SessionExpiredLog);

        status.Problem.Should().Be(ESvoRayFreeTurnProblem.VkSession);
        status.LastError.Should().Contain("VK_SESSION_EXPIRED", "the code on its own line belongs to the error before it");
        SvoRayFreeTurnClient.ShouldDropSession(status.Problem, usesVkSession: true).Should().BeTrue();
        SvoRayFreeTurnClient.ShouldDropSession(status.Problem, usesVkSession: false).Should().BeFalse("a guest link has no session to drop");
        SvoRayFreeTurnClient.DescribeFailure(status.Problem).Should().Be(ResUI.SvoRayFreeTurnStateVkLogin);
    }

    [Test]
    [Arguments("2026/12/05 12:00:00 [WARN] [STREAM 1] [VK Auth] VK session rejected by login.vk.ru")]
    [Arguments("2026/12/05 12:00:00 [ERROR] vk session file \"C:\\data\\vk_session.json\": vk: empty or invalid cookies")]
    [Arguments("2026/12/05 12:00:00 [ERROR] сессия VK не найдена: задайте переменную окружения VK_COOKIES или флаг -vk-cookies-file (куки из браузера с vk.ru)")]
    [Arguments("2026/12/05 12:00:00 [ERROR] [STREAM 1] provider fatal: no streams alive")]
    public void ReadLogLine_SessionMarkers_ShouldPointAtTheSession(string line)
    {
        var status = SvoRayFreeTurnClient.ReadLogLine(Starting, line);
        if (line.Contains("no streams alive", StringComparison.Ordinal))
        {
            status.Problem.Should().Be(ESvoRayFreeTurnProblem.Unknown, "that line alone does not say why");
            SvoRayFreeTurnClient.ReadLogLine(status, "VK_SESSION_REQUIRED").Problem.Should().Be(ESvoRayFreeTurnProblem.VkSession);
            return;
        }
        status.Problem.Should().Be(ESvoRayFreeTurnProblem.VkSession);
    }

    [Test]
    public void ReadLogLine_DeadCallOrGuestLink_ShouldPointAtTheLink()
    {
        StatusAfter(InvalidJoinLinkLog).Problem.Should().Be(ESvoRayFreeTurnProblem.LinkInvalid);
        StatusAfter("2026/12/05 12:00:02 [ERROR] fatal: provider fatal: no streams alive\nCALL_FULL (code=1 msg=full)").Problem
            .Should().Be(ESvoRayFreeTurnProblem.LinkInvalid);
        var guest = StatusAfter(WorkspaceRejectedLog);
        guest.Problem.Should().Be(ESvoRayFreeTurnProblem.LinkInvalid);
        guest.LastError.Should().EndWith("VK WorkSpace: guest invitation rejected, status 404");
    }

    [Test]
    public void ReadLogLine_SessionProblem_ShouldOutrankALinkOrNetworkOne()
    {
        var status = StatusAfter(SessionExpiredLog + "\n" + InvalidJoinLinkLog);

        status.Problem.Should().Be(ESvoRayFreeTurnProblem.VkSession, "without a session nothing else can be fixed");
        SvoRayFreeTurnClient.ClassifyError("dial tcp: i/o timeout", ESvoRayFreeTurnProblem.VkSession).Should().Be(ESvoRayFreeTurnProblem.VkSession);
        SvoRayFreeTurnClient.ClassifyError("web_token: VK rate limit (http 429 from login.vk.ru)", ESvoRayFreeTurnProblem.Unknown)
            .Should().Be(ESvoRayFreeTurnProblem.Network, "waiting helps against a rate limit");
    }

    [Test]
    public void ReadLogLine_UnstampedLineWithoutAnError_ShouldChangeNothing()
    {
        // A line without a date after no error at all is nobody's continuation.
        SvoRayFreeTurnClient.ReadLogLine(Starting, "INVALID_JOIN_LINK").Should().Be(Starting);
    }

    [Test]
    public void ReadLogLine_OldCaptchaLines_ShouldChangeNothing()
    {
        // free-turn-proxy 5 has no captcha for VK calls; nothing of the old flow comes back.
        SvoRayFreeTurnClient.ReadLogLine(Starting, "2026/11/28 12:00:00 [WARN] [Captcha] ACTION REQUIRED: manual captcha solving needed")
            .Should().Be(Starting);
    }

    [Test]
    public void BuildEnvironment_ShouldNotPassOnAVkSessionOfTheUsersEnvironment()
    {
        var current = new Hashtable
        {
            ["SystemRoot"] = @"C:\Windows",
            ["VK_COOKIES"] = "remixsid=placeholder",
            ["vk_user_agent"] = "Placeholder/1.0",
        };

        var environment = SvoRayFreeTurnClient.BuildEnvironment(current, "client-folder");

        environment.Keys.Should().BeEquivalentTo(["SystemRoot", "PATH"], "SvoRay alone tells the client which session to use");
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
        SvoRayFreeTurnClient.DescribeFailure(ESvoRayFreeTurnProblem.VkSession).Should().NotBe(link).And.NotBe(network);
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
        SvoRayFreeTurnSettings.DescribeState(profile, Starting with { State = ESvoRayFreeTurnState.WaitingForVkLogin })
            .Should().Be(ResUI.SvoRayFreeTurnStateVkLogin);
        SvoRayFreeTurnSettings.DescribeClientId(profile).Should().Contain("laptop-01");
    }

    [Test]
    public async Task Client_WithoutAVkSession_ShouldWaitAndStartOnlyOnceTheUserSignedIn()
    {
        // A folder of this test's own; the client exe does not exist, so nothing ever runs.
        var folder = Path.Combine(AppContext.BaseDirectory, "svoray-freeturn-gate-tests", Guid.NewGuid().ToString("N"));
        var session = new SvoRayVkSession(folder);
        var built = 0;
        var settings = new SvoRayFreeTurnClientSettings("link|call", "Test", Path.Combine(folder, "missing-client.exe"),
            _ =>
            {
                Interlocked.Increment(ref built);
                return ["-placeholder"];
            },
            null,
            session);
        var client = new SvoRayFreeTurnClient(settings);
        try
        {
            (await WaitForAsync(() => client.Status.State == ESvoRayFreeTurnState.WaitingForVkLogin)).Should().BeTrue();
            await Task.Delay(200);
            Volatile.Read(ref built).Should().Be(0, "no VK login is tried without a session");

            session.Save([KeyValuePair.Create("remixsid", "placeholder")], null).Should().BeTrue();

            (await WaitForAsync(() => Volatile.Read(ref built) > 0)).Should().BeTrue("a saved sign-in starts the client at once");
        }
        finally
        {
            client.Dispose();
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task<bool> WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200; i++)
        {
            if (condition())
            {
                return true;
            }
            await Task.Delay(50);
        }
        return condition();
    }

    [Test]
    public void CoresPin_FreeTurnClient_ShouldBeAVersion5ReleaseExe()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "build", "cores.json")))
        {
            dir = dir.Parent;
        }
        dir.Should().NotBeNull("build/cores.json is above the test assembly");
        var pin = JsonNode.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "build", "cores.json")))!["freeturn"]!;

        var version = pin["version"]!.GetValue<string>();
        Version.Parse(version).Major.Should().BeGreaterThanOrEqualTo(5,
            "SvoRay passes -vk-cookies-file and the workspace provider, which client 4 refuses");
        pin["url"]!.GetValue<string>().Should().Be(
            $"https://github.com/{SvoRayFreeTurnManager.ClientRepository}/releases/download/v{version}/client-windows-amd64.exe");
        pin["sha256"]!.GetValue<string>().Should().MatchRegex("^[0-9a-f]{64}$");
    }
}
