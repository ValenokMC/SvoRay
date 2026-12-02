using ServiceLib.Tests.CoreConfig;
using ServiceLib.Tests.Fmt;

namespace ServiceLib.Tests.Manager;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// Which FreeTurn clients run: reached only from the config the core runs, kept while the
/// connection stays the same (also across a subscription refresh), stopped once no config asks
/// for them or the config that started them failed.
/// </summary>
// AppManagerConfigKey too: every generated TUN config reads the FindClientExe these tests replace, and
// a config generated meanwhile got a rule for their made-up client.
[NotInParallel([nameof(SvoRayFreeTurnManagerTests), CoreConfigTestFactory.AppManagerConfigKey, "SvoRayKillSwitch", nameof(SvoRayCoreGuard)])]
public class SvoRayFreeTurnManagerTests
{
    private const string CallLink = "https://vk.com/call/join/test-call";

    private sealed class FakeClient(SvoRayFreeTurnClientSettings settings, int port) : ISvoRayFreeTurnClient
    {
        public SvoRayFreeTurnClientSettings Settings { get; } = settings;
        public bool Disposed { get; private set; }
        public int ListenPort { get; } = port;
        public SvoRayFreeTurnStatus Status { get; private set; } = new() { Key = settings.Key, Remarks = settings.Remarks };
        public event Action? StatusChanged;

        public void Become(ESvoRayFreeTurnState state)
        {
            Status = Status with { State = state, CaptchaUrl = null };
            StatusChanged?.Invoke();
        }

        public void ShowCaptchaPage()
        {
            Status = Status with { State = ESvoRayFreeTurnState.WaitingForCaptcha, CaptchaUrl = SvoRayFreeTurnClient.CaptchaPageUrl };
            StatusChanged?.Invoke();
        }

        public void Dispose()
        {
            Disposed = true;
            StatusChanged = null;
        }
    }

    private sealed class Collector(List<string> target) : IObserver<string>
    {
        public void OnNext(string value) => target.Add(value);
        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }

    private static readonly Func<string, string?> RealGuard = SvoRayCoreGuard.FindProblem;

    private readonly List<FakeClient> _started = [];
    private string _exe = string.Empty;

    [Before(Test)]
    public void SetUp()
    {
        // The test folder is the user's own; the guard's verdict on it is tested where it matters.
        SvoRayCoreGuard.FindProblem = _ => null;
        // Next to the test assembly, never under a folder an environment variable names.
        var folder = Path.Combine(AppContext.BaseDirectory, "freeturn-tests");
        Directory.CreateDirectory(folder);
        _exe = Path.Combine(folder, $"svoray-freeturn-{Guid.NewGuid():N}.exe");
        File.WriteAllText(_exe, string.Empty);
        var manager = SvoRayFreeTurnManager.Instance;
        manager.StopAll();
        manager.GetOptions = () => SvoRayFreeTurnOptions.None;
        manager.FindClientExe = () => _exe;
        manager.CreateClient = settings =>
        {
            var client = new FakeClient(settings, 40000 + _started.Count);
            _started.Add(client);
            return client;
        };
    }

    [After(Test)]
    public void TearDown()
    {
        var manager = SvoRayFreeTurnManager.Instance;
        manager.StopAll();
        manager.CreateClient = settings => new SvoRayFreeTurnClient(settings);
        manager.FindClientExe = SvoRayFreeTurnManager.DefaultClientExe;
        manager.GetOptions = () => SvoRayFreeTurnOptions.From(AppManager.Instance.Config?.SvoRayItem);
        SvoRayCoreGuard.FindProblem = RealGuard;
        File.Delete(_exe);
    }

    private static ProfileItem Profile(string indexId = "ft-1", string? callLink = CallLink)
    {
        var item = SvoRayFreeTurnFmt.Resolve(SvoRayFreeTurnFmtTests.Encode(SvoRayFreeTurnFmtTests.Payload()), out var msg)
                   ?? throw new InvalidOperationException(msg);
        item.IndexId = indexId;
        item.SetProtocolExtra(item.GetProtocolExtra() with { FreeTurnCallLink = callLink });
        return item;
    }

    private static (string, int)? Resolve(ProfileItem profile)
    {
        using var scope = SvoRayFreeTurnManager.AllowStart();
        return SvoRayFreeTurnManager.Instance.TryResolveEndpoint(profile);
    }

    [Test]
    public void TryResolveEndpoint_OtherProfile_ShouldBeNull()
    {
        var plain = new ProfileItem { ConfigType = EConfigType.WireGuard, Address = "203.0.113.20", Port = 51820 };

        SvoRayFreeTurnManager.Instance.TryResolveEndpoint(plain).Should().BeNull();
        _started.Should().BeEmpty();
    }

    [Test]
    public void TryResolveEndpoint_ForTheRunningConfig_ShouldStartOneClientAndReuseIt()
    {
        var profile = Profile();

        var first = Resolve(profile);
        var again = Resolve(profile);

        first.Should().Be(("127.0.0.1", 40000));
        again.Should().Be(first);
        _started.Should().ContainSingle();
        _started[0].Settings.ExePath.Should().Be(_exe);
        _started[0].Settings.Key.Should().Be(SvoRayFreeTurnManager.KeyOf(profile));
        _started[0].Settings.BuildArguments(40000).Should().Contain($"-links={CallLink}");
    }

    [Test]
    public void TryResolveEndpoint_OutsideTheRunningConfig_ShouldNeverReachAClient()
    {
        var profile = Profile();
        SvoRayFreeTurnManager.Instance.TryResolveEndpoint(profile).Should().Be(SvoRayFreeTurnManager.DeadEnd);
        _started.Should().BeEmpty("a delay test must not log into VK calls");

        Resolve(profile);
        SvoRayFreeTurnManager.Instance.TryResolveEndpoint(profile).Should().Be(SvoRayFreeTurnManager.DeadEnd,
            "the client answers the last local sender only, so a test would take over the live tunnel");
    }

    [Test]
    public void TryResolveEndpoint_SameConnectionUnderANewId_ShouldKeepTheClientAndItsPort()
    {
        // What a subscription refresh does: the same server comes back under a new id.
        var first = Resolve(Profile("ft-before-refresh"));
        SvoRayFreeTurnManager.Instance.MarkStale();
        var again = Resolve(Profile("ft-after-refresh"));
        SvoRayFreeTurnManager.Instance.StopStale();

        again.Should().Be(first, "the core config, and so the running core, stays the same");
        _started.Should().ContainSingle();
        _started[0].Disposed.Should().BeFalse();
    }

    [Test]
    public void TryResolveEndpoint_AwgRelayManager_ShouldAnswerWithTheFreeTurnClient()
    {
        // Port 40000 is the fake FreeTurn client's, so this is the FreeTurn answer, not a relay's.
        // (The relay count is shared with the AWG relay tests running alongside, so it is not checked.)
        using (SvoRayFreeTurnManager.AllowStart())
        {
            AwgRelayManager.Instance.ResolveEndpoint(Profile(), null).Should().Be(("127.0.0.1", 40000));
        }
        _started.Should().ContainSingle();
    }

    [Test]
    public async Task TryResolveEndpoint_WithoutCallLink_ShouldAskForItAndStartNothing()
    {
        var asked = new List<string>();
        using var subscription = SvoRayFreeTurnManager.SetupRequested.AsObservable().Subscribe(new Collector(asked));

        Resolve(Profile(callLink: null)).Should().Be(SvoRayFreeTurnManager.DeadEnd);

        await Task.Yield();
        asked.Should().Equal("ft-1");
        _started.Should().BeEmpty();
    }

    [Test]
    public async Task Captcha_ShouldBeAnnouncedOncePerCaptchaWhenItsPageIsUp()
    {
        var asked = new List<string>();
        var setup = new List<string>();
        using var captcha = SvoRayFreeTurnManager.CaptchaRequested.AsObservable().Subscribe(new Collector(asked));
        using var subscription = SvoRayFreeTurnManager.SetupRequested.AsObservable().Subscribe(new Collector(setup));
        Resolve(Profile());

        _started[0].Become(ESvoRayFreeTurnState.WaitingForCaptcha);
        asked.Should().BeEmpty("the page is not up yet");
        _started[0].ShowCaptchaPage();
        _started[0].ShowCaptchaPage();
        _started[0].Become(ESvoRayFreeTurnState.Connected);
        _started[0].ShowCaptchaPage();

        await Task.Yield();
        asked.Should().Equal("ft-1", "ft-1");
        setup.Should().BeEmpty("a captcha shows on the home screen and in the tray, not by leaving it");
        SvoRayFreeTurnManager.Instance.GetStatus(Profile("another-id"))!.State.Should().Be(ESvoRayFreeTurnState.WaitingForCaptcha);
    }

    [Test]
    public void CaptchaSolved_ShouldBeRaisedOnceWhenAnOfferedCaptchaIsBehindTheClient()
    {
        var solved = new List<string>();
        using var subscription = SvoRayFreeTurnManager.CaptchaSolved.AsObservable().Subscribe(new Collector(solved));
        Resolve(Profile());
        var client = _started[0];

        client.Become(ESvoRayFreeTurnState.WaitingForCaptcha);
        client.Become(ESvoRayFreeTurnState.Starting);
        solved.Should().BeEmpty("no captcha page was offered, so the user solved nothing");

        client.ShowCaptchaPage();
        client.Become(ESvoRayFreeTurnState.Starting);
        client.Become(ESvoRayFreeTurnState.Connected);
        solved.Should().Equal("ft-1");

        client.ShowCaptchaPage();
        client.Become(ESvoRayFreeTurnState.Connected);
        solved.Should().Equal(["ft-1", "ft-1"], "the relay coming up also means the captcha was solved");

        client.ShowCaptchaPage();
        client.Become(ESvoRayFreeTurnState.Restarting);
        client.Become(ESvoRayFreeTurnState.Connected);
        solved.Should().HaveCount(2, "a client that stopped did not get the captcha's token");
    }

    [Test]
    [Arguments(false, false, ESvoRayCaptchaReturn.TrayNotice)]
    [Arguments(true, false, ESvoRayCaptchaReturn.BringToFront)]
    [Arguments(false, true, ESvoRayCaptchaReturn.BringToFront)]
    [Arguments(true, true, ESvoRayCaptchaReturn.BringToFront)]
    public void CaptchaReturn_ShouldLeaveATrayWindowInTheTray(bool visibleWhenAsked, bool visibleNow, ESvoRayCaptchaReturn expected)
    {
        SvoRayCaptchaReturn.Decide(visibleWhenAsked, visibleNow).Should().Be(expected);
    }

    [Test]
    public void TryResolveEndpoint_ExpertOptions_ShouldGoOverTheLinkInANewClient()
    {
        var profile = Profile();
        Resolve(profile);
        _started[0].Settings.BuildArguments(1).Should().Contain(["-n=1", "-transport=tcp"]).And.NotContain(a => a.StartsWith("-streams-per-cred"));

        SvoRayFreeTurnManager.Instance.GetOptions = () => new SvoRayFreeTurnOptions(Streams: 8, StreamsPerCred: 4, Transport: "udp");
        SvoRayFreeTurnManager.Instance.MarkStale();
        Resolve(profile);
        SvoRayFreeTurnManager.Instance.StopStale();

        _started.Should().HaveCount(2, "a client keeps the options it started with");
        _started[0].Disposed.Should().BeTrue();
        _started[1].Settings.BuildArguments(1).Should().Contain(["-n=8", "-streams-per-cred=4", "-transport=udp"])
            .And.NotContain(["-n=1", "-transport=tcp"]);
    }

    [Test]
    public void Options_ShouldKeepTheLinksValue_WhenUnsetOrOutOfRange()
    {
        var link = SvoRayFreeTurnFmt.GetLink(Profile())!;

        SvoRayFreeTurnOptions.None.ApplyTo(link).Should().Be(link);
        new SvoRayFreeTurnOptions(Streams: 65, StreamsPerCred: -1, Transport: "quic").ApplyTo(link).Should().Be(link);
        SvoRayFreeTurnOptions.From(new SvoRayItem { FreeTurnTransport = "" }).Should().Be(SvoRayFreeTurnOptions.None);
        SvoRayFreeTurnOptions.None.Key.Should().BeEmpty("a client started without options keeps its key across an update");
        SvoRayFreeTurnOptions.IsValidStreams(0).Should().BeTrue();
        SvoRayFreeTurnOptions.IsValidStreams(SvoRayFreeTurnLink.MaxStreams).Should().BeTrue();
        SvoRayFreeTurnOptions.IsValidStreams(SvoRayFreeTurnLink.MaxStreams + 1).Should().BeFalse();
    }

    [Test]
    public void ClientExe_ShouldBeInTheProgramFoldersBinWithTheCores()
    {
        SvoRayFreeTurnManager.DefaultClientExe().Should().Be(
            Path.Combine(Utils.GetCoreBinPath(""), "freeturn", "freeturn-client.exe"));
    }

    [Test]
    public void KillSwitch_ShouldTrustTheFreeTurnClient_WhileTheGuardAcceptsIt()
    {
        // With the kill switch on the client must still reach VK itself; it is let through by its
        // path only, as one of the programs of the program folder's bin. An unlikely name in the
        // client's folder, so a real client is never touched.
        var folder = Path.GetDirectoryName(SvoRayFreeTurnManager.DefaultClientExe())!;
        var exe = Path.Combine(folder, $"svoray-freeturn-{Guid.NewGuid():N}.exe");
        var made = !Directory.Exists(folder);
        Directory.CreateDirectory(folder);
        File.WriteAllText(exe, string.Empty);
        try
        {
            SvoRayKillSwitch.DefaultTrustedApps().Should().Contain(exe);

            SvoRayCoreGuard.FindProblem = path => path == exe ? folder : null;
            SvoRayKillSwitch.DefaultTrustedApps().Should().NotContain(exe, "a client SvoRay would not start opens nothing");
        }
        finally
        {
            File.Delete(exe);
            if (made)
            {
                Directory.Delete(folder);
            }
        }
    }

    [Test]
    public void TryResolveEndpoint_ClientTheGuardRefuses_ShouldGoNowhereAndSaySo()
    {
        var notices = new List<string>();
        using var subscription = AppEvents.SendSnackMsgRequested.AsObservable().Subscribe(new Collector(notices));
        var folder = Path.GetDirectoryName(_exe)!;
        SvoRayCoreGuard.FindProblem = path => path == _exe ? folder : null;

        Resolve(Profile()).Should().Be(SvoRayFreeTurnManager.DeadEnd);

        _started.Should().BeEmpty();
        // Contain, not Equal: a test of another class running beside this one may post a notice too.
        notices.Should().Contain(SvoRayCoreGuard.RefusedMessage(_exe, folder));
    }

    [Test]
    public void SeedDataBin_ShouldLeaveTheFreeTurnClientInTheProgramFolder()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "freeturn-tests", Guid.NewGuid().ToString("N"));
        var program = Path.Combine(root, "program-bin");
        var data = Path.Combine(root, "data-bin");
        var client = Path.Combine(SvoRayFreeTurnManager.ClientFolder, SvoRayFreeTurnManager.ClientExeName);
        Directory.CreateDirectory(Path.Combine(program, SvoRayFreeTurnManager.ClientFolder));
        File.WriteAllText(Path.Combine(program, "geosite.dat"), "x");
        File.WriteAllText(Path.Combine(program, client), "x");
        File.WriteAllText(Path.Combine(program, SvoRayFreeTurnManager.ClientFolder, "LICENSE.txt"), "x");
        // A copy an earlier build left in the data folder: unused now, and not deleted as administrator.
        Directory.CreateDirectory(Path.Combine(data, SvoRayFreeTurnManager.ClientFolder));
        File.WriteAllText(Path.Combine(data, client), "old");
        try
        {
            CoreManager.SeedDataBin(program, data).Should().Be(1);

            Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(data, path))
                .Order(StringComparer.Ordinal)
                .Should().Equal(client, "geosite.dat");
            File.ReadAllText(Path.Combine(data, client)).Should().Be("old");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public void TryResolveEndpoint_MissingClient_ShouldGoNowhere()
    {
        File.Delete(_exe);

        Resolve(Profile()).Should().Be(SvoRayFreeTurnManager.DeadEnd);
        _started.Should().BeEmpty();
    }

    [Test]
    public void TryResolveEndpoint_NewCallLink_ShouldStartAFreshClient()
    {
        Resolve(Profile());
        Resolve(Profile(callLink: "https://vk.com/call/join/other-call"));

        _started.Should().HaveCount(2);
    }

    [Test]
    public void Abandon_ShouldStopOnlyTheClientsItsScopeStarted()
    {
        Resolve(Profile("ft-running"));

        var scope = SvoRayFreeTurnManager.AllowStart();
        using (scope)
        {
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(Profile("ft-running"));
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(Profile("ft-new", "https://vk.com/call/join/new-call"));
        }
        scope.Abandon();

        _started.Should().HaveCount(2);
        _started[0].Disposed.Should().BeFalse("it was running before the failed config");
        _started[1].Disposed.Should().BeTrue();
        SvoRayFreeTurnManager.Instance.Count.Should().Be(1);
    }

    [Test]
    public void StopStale_ShouldStopOnlyTheClientsTheNewConfigDidNotAskFor()
    {
        var kept = Profile("ft-kept");
        var dropped = Profile("ft-dropped", "https://vk.com/call/join/dropped-call");
        Resolve(kept);
        Resolve(dropped);

        SvoRayFreeTurnManager.Instance.MarkStale();
        Resolve(kept);
        SvoRayFreeTurnManager.Instance.StopStale();

        _started.Single(c => c.Settings.Key == SvoRayFreeTurnManager.KeyOf(kept)).Disposed.Should().BeFalse();
        _started.Single(c => c.Settings.Key == SvoRayFreeTurnManager.KeyOf(dropped)).Disposed.Should().BeTrue();
        SvoRayFreeTurnManager.Instance.GetStatuses().Select(s => s.Key).Should().Equal(SvoRayFreeTurnManager.KeyOf(kept));

        SvoRayFreeTurnManager.Instance.StopAll();
        _started.Should().OnlyContain(c => c.Disposed);
        SvoRayFreeTurnManager.Instance.Count.Should().Be(0);
    }

    [Test]
    public void CarryCallLinks_ShouldKeepTheTypedCallLinkAcrossARefresh()
    {
        var before = Profile("ft-old");
        var after = Profile("ft-new", callLink: null);
        var unrelated = new ProfileItem { IndexId = "plain", ConfigType = EConfigType.VLESS, Address = "203.0.113.30", Port = 443 };

        var changed = SvoRayFreeTurnSettings.CarryCallLinks([before], [after, unrelated]);

        changed.Should().Equal(after);
        after.GetProtocolExtra().FreeTurnCallLink.Should().Be(CallLink);
        SvoRayFreeTurnManager.KeyOf(after).Should().Be(SvoRayFreeTurnManager.KeyOf(before));
        SvoRayFreeTurnSettings.CarryCallLinks([before], [after]).Should().BeEmpty("a profile that has a call link keeps its own");
    }

    [Test]
    public void TryResolveEndpoint_ClientThatGaveUp_ShouldStartAfreshOnTheNextConnect()
    {
        var profile = Profile();
        Resolve(profile);
        _started[0].Become(ESvoRayFreeTurnState.Failed);

        var again = Resolve(profile);

        _started.Should().HaveCount(2);
        _started[0].Disposed.Should().BeTrue();
        again.Should().Be(("127.0.0.1", _started[1].ListenPort));
        SvoRayFreeTurnManager.Instance.Count.Should().Be(1);
    }

    [Test]
    public void CarryCallLinks_ChangedLink_ShouldStillFindTheSameServerByAddressAndName()
    {
        var before = Profile("ft-old");
        var payload = SvoRayFreeTurnFmtTests.Payload();
        payload["n"] = 2; // the owner changed a setting, so the link differs
        var after = SvoRayFreeTurnFmt.Resolve(SvoRayFreeTurnFmtTests.Encode(payload), out _)!;
        after.IndexId = "ft-new";
        after.GetProtocolExtra().FreeTurnLink.Should().NotBe(before.GetProtocolExtra().FreeTurnLink);

        SvoRayFreeTurnSettings.CarryCallLinks([before], [after]).Should().Equal(after);
        after.GetProtocolExtra().FreeTurnCallLink.Should().Be(CallLink);
    }
}
