using ServiceLib.Tests.Fmt;

namespace ServiceLib.Tests.Manager;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// Which FreeTurn clients run: started only for the config the core runs, reused while the
/// settings stay the same, stopped once no config asks for them.
/// </summary>
[NotInParallel(nameof(SvoRayFreeTurnManagerTests))]
public class SvoRayFreeTurnManagerTests
{
    private const string CallLink = "https://vk.com/call/join/test-call";

    private sealed class FakeClient(SvoRayFreeTurnClientSettings settings, int port) : ISvoRayFreeTurnClient
    {
        public SvoRayFreeTurnClientSettings Settings { get; } = settings;
        public bool Disposed { get; private set; }
        public int ListenPort { get; } = port;
        public SvoRayFreeTurnStatus Status { get; } = new() { IndexId = settings.IndexId, Remarks = settings.Remarks };
        public event Action? StatusChanged;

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

    [Test]
    public void TryResolveEndpoint_OtherProfile_ShouldBeNull()
    {
        var plain = new ProfileItem { ConfigType = EConfigType.WireGuard, Address = "203.0.113.20", Port = 51820 };

        SvoRayFreeTurnManager.Instance.TryResolveEndpoint(plain).Should().BeNull();
        _started.Should().BeEmpty();
    }

    [Test]
    public void TryResolveEndpoint_OutsideTheRunningConfig_ShouldNotStartAClient()
    {
        var endpoint = SvoRayFreeTurnManager.Instance.TryResolveEndpoint(Profile());

        endpoint.Should().Be(SvoRayFreeTurnManager.DeadEnd);
        _started.Should().BeEmpty("a delay test must not log into VK calls");
    }

    [Test]
    public void TryResolveEndpoint_ForTheRunningConfig_ShouldStartOneClientAndReuseIt()
    {
        var profile = Profile();
        (string, int)? first;
        (string, int)? again;
        using (SvoRayFreeTurnManager.AllowStart())
        {
            first = SvoRayFreeTurnManager.Instance.TryResolveEndpoint(profile);
            again = SvoRayFreeTurnManager.Instance.TryResolveEndpoint(profile);
        }
        var outside = SvoRayFreeTurnManager.Instance.TryResolveEndpoint(profile);

        first.Should().Be(("127.0.0.1", 40000));
        again.Should().Be(first);
        outside.Should().Be(first, "a running client serves every config of the same profile");
        _started.Should().ContainSingle();
        _started[0].Settings.ExePath.Should().Be(_exe);
        _started[0].Settings.BuildArguments(40000).Should().Contain($"-links={CallLink}");
    }

    [Test]
    public void TryResolveEndpoint_AwgRelayManager_ShouldAnswerWithTheFreeTurnClient()
    {
        using (SvoRayFreeTurnManager.AllowStart())
        {
            AwgRelayManager.Instance.ResolveEndpoint(Profile(), null).Should().Be(("127.0.0.1", 40000));
        }
        AwgRelayManager.Instance.Count.Should().Be(0);
    }

    [Test]
    public async Task TryResolveEndpoint_WithoutCallLink_ShouldAskForItAndStartNothing()
    {
        var asked = new List<string>();
        using var subscription = SvoRayFreeTurnManager.SetupRequested.AsObservable().Subscribe(new Collector(asked));

        using (SvoRayFreeTurnManager.AllowStart())
        {
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(Profile(callLink: null)).Should().Be(SvoRayFreeTurnManager.DeadEnd);
        }

        await Task.Yield();
        asked.Should().Equal("ft-1");
        _started.Should().BeEmpty();
    }

    [Test]
    public void TryResolveEndpoint_MissingClient_ShouldGoNowhere()
    {
        File.Delete(_exe);

        using (SvoRayFreeTurnManager.AllowStart())
        {
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(Profile()).Should().Be(SvoRayFreeTurnManager.DeadEnd);
        }
        _started.Should().BeEmpty();
    }

    [Test]
    public void TryResolveEndpoint_NewCallLink_ShouldStartAFreshClient()
    {
        using (SvoRayFreeTurnManager.AllowStart())
        {
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(Profile());
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(Profile(callLink: "https://vk.com/call/join/other-call"));
        }

        _started.Should().HaveCount(2);
    }

    [Test]
    public void StopStale_ShouldStopOnlyTheClientsTheNewConfigDidNotAskFor()
    {
        var kept = Profile("ft-kept");
        var dropped = Profile("ft-dropped");
        using (SvoRayFreeTurnManager.AllowStart())
        {
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(kept);
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(dropped);

            SvoRayFreeTurnManager.Instance.MarkStale();
            SvoRayFreeTurnManager.Instance.TryResolveEndpoint(kept);
        }
        SvoRayFreeTurnManager.Instance.StopStale();

        _started.Single(c => c.Settings.IndexId == "ft-kept").Disposed.Should().BeFalse();
        _started.Single(c => c.Settings.IndexId == "ft-dropped").Disposed.Should().BeTrue();
        SvoRayFreeTurnManager.Instance.GetStatuses().Select(s => s.IndexId).Should().Equal("ft-kept");

        SvoRayFreeTurnManager.Instance.StopAll();
        _started.Should().OnlyContain(c => c.Disposed);
        SvoRayFreeTurnManager.Instance.Count.Should().Be(0);
    }
}
