using ServiceLib.Tests.Fmt;

namespace ServiceLib.Tests.Manager;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// Which FreeTurn clients run: reached only from the config the core runs, kept while the
/// connection stays the same (also across a subscription refresh), stopped once no config asks
/// for them or the config that started them failed.
/// </summary>
[NotInParallel([nameof(SvoRayFreeTurnManagerTests), "SvoRayKillSwitch"])]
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

    private readonly List<FakeClient> _started = [];
    private string _exe = string.Empty;

    [Before(Test)]
    public void SetUp()
    {
        // Next to the test assembly, never under a folder an environment variable names.
        var folder = Path.Combine(AppContext.BaseDirectory, "freeturn-tests");
        Directory.CreateDirectory(folder);
        _exe = Path.Combine(folder, $"svoray-freeturn-{Guid.NewGuid():N}.exe");
        File.WriteAllText(_exe, string.Empty);
        var manager = SvoRayFreeTurnManager.Instance;
        manager.StopAll();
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
    public void KillSwitch_ShouldTrustTheFreeTurnClient()
    {
        // With the kill switch on the client must still reach VK itself; it is let through by its path only.
        SvoRayKillSwitch.FindTrustedApps().Should().Contain(_exe);

        File.Delete(_exe);
        SvoRayKillSwitch.FindTrustedApps().Should().NotContain(_exe, "a client that is not installed opens nothing");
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

    [Test]
    public void CopyBinFolder_ShouldLeaveTheFreeTurnClientInTheProgramFolder()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "freeturn-tests", Guid.NewGuid().ToString("N"));
        var from = Path.Combine(root, "program-bin");
        var to = Path.Combine(root, "data-bin");
        Directory.CreateDirectory(Path.Combine(from, "xray"));
        Directory.CreateDirectory(Path.Combine(from, SvoRayFreeTurnManager.ClientFolder));
        File.WriteAllText(Path.Combine(from, "geosite.dat"), "x");
        File.WriteAllText(Path.Combine(from, "xray", "xray.exe"), "x");
        File.WriteAllText(Path.Combine(from, SvoRayFreeTurnManager.ClientFolder, SvoRayFreeTurnManager.ClientExeName), "x");
        // A copy an earlier build left in the data folder.
        Directory.CreateDirectory(Path.Combine(to, SvoRayFreeTurnManager.ClientFolder));
        File.WriteAllText(Path.Combine(to, SvoRayFreeTurnManager.ClientFolder, SvoRayFreeTurnManager.ClientExeName), "old");
        try
        {
            CoreManager.CopyBinFolder(from, to);

            File.Exists(Path.Combine(to, "geosite.dat")).Should().BeTrue();
            File.Exists(Path.Combine(to, "xray", "xray.exe")).Should().BeTrue();
            Directory.Exists(Path.Combine(to, SvoRayFreeTurnManager.ClientFolder)).Should().BeFalse();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
