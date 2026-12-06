using ServiceLib.Tests.CoreConfig;
using ServiceLib.Tests.Fmt;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// A subscription refreshed end to end, as the scheduler and the refresh button do it
/// (<see cref="SubscriptionHandler.UpdateProcess"/>), against a small HTTP server on loopback:
/// a good answer replaces the servers and keeps what the user chose (the server in use, the
/// FreeTurn call link, "Auto (fastest)"), a bad answer keeps everything, and one subscription's
/// refresh never touches another's servers.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRaySubscriptionRefreshFlowTests
{
    private const string CallLink = "https://vk.com/call/join/test-call";

    private static string Link(string name, int i) =>
        $"vless://00000000-0000-0000-0000-{i:D12}@{name}.example.com:443?type=tcp&security=none#{name}";

    private static string Body(params string[] names)
    {
        var lines = names.Select((name, i) => Link(name, i)).ToList();
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n", lines)));
    }

    private static string FreeTurnLink() => SvoRayFreeTurnFmtTests.Encode(SvoRayFreeTurnFmtTests.Payload());

    private static Dictionary<string, string> RoutingHeaders()
    {
        const string profile = """{"RouteOrder":"block-proxy-direct","DirectSites":["domain:bank.example"],"BlockSites":["domain:ads.example"]}""";
        return new Dictionary<string, string>
        {
            [SvoRayServerRouting.HeaderName] = "happ://routing/onadd/" + Convert.ToBase64String(Encoding.UTF8.GetBytes(profile)),
            [SvoRaySubscriptionLabel.HeaderName] = "Provider",
        };
    }

    private static async Task<(Config Config, List<string> Messages)> SetUpAsync()
    {
        await CertPemManager.Instance.Init(new Config { GuiItem = new GUIItem() });
        var config = CoreConfigTestFactory.CreateConfig();
        CoreConfigTestFactory.BindAppManagerConfig(config);
        SQLiteHelper.Instance.CreateTable<SubItem>();
        SQLiteHelper.Instance.CreateTable<ProfileItem>();
        return (config, []);
    }

    private static async Task<string> AddSubscriptionAsync(string url)
    {
        var subId = $"sub-{Guid.NewGuid():N}";
        await SQLiteHelper.Instance.ReplaceAsync(new SubItem { Id = subId, Remarks = subId, Url = url, Enabled = true });
        return subId;
    }

    private static async Task<bool> RefreshAsync(Config config, string subId, List<string> messages)
    {
        return await SubscriptionHandler.UpdateProcess(config, subId, false, (_, msg) =>
        {
            lock (messages)
            {
                messages.Add(msg);
            }
            return Task.CompletedTask;
        }).WaitAsync(TimeSpan.FromMinutes(3));
    }

    private static async Task<List<ProfileItem>> ServersAsync(string subId) =>
        (await AppManager.Instance.ProfileItems(subId) ?? []).OrderBy(p => p.Remarks).ToList();

    [Test]
    public async Task Refresh_ShouldReplaceOnGoodAnswersAndKeepEverythingOnBadOnes()
    {
        var (config, messages) = await SetUpAsync();
        await using var server = new SubscriptionServer();
        var subId = await AddSubscriptionAsync(server.UrlFor("a"));

        // First download: three servers, a FreeTurn server and the provider's routing.
        server.Set("a", 200, Convert.ToBase64String(Encoding.UTF8.GetBytes(
            string.Join("\n", Link("a0", 0), Link("a1", 1), Link("a2", 2), FreeTurnLink()))), RoutingHeaders());
        (await RefreshAsync(config, subId, messages)).Should().BeTrue(string.Join(" | ", messages));
        var first = await ServersAsync(subId);
        first.Select(p => p.Remarks).Should().Equal("a0", "a1", "a2", "Test server");
        var sub = (await AppManager.Instance.GetSubItem(subId))!;
        sub.RoutingProfile.Should().NotBeNull();
        SvoRayServerRouting.Parse(sub.RoutingProfile)!.DirectSites.Should().Equal("domain:bank.example");
        sub.LastSuccessTime.Should().BeGreaterThan(0);
        sub.FailedRefreshCount.Should().Be(0);

        // What the user chose: the server in use, the call link, the automatic choice.
        var freeTurn = first.Single(p => p.Remarks == "Test server");
        freeTurn.SetProtocolExtra(freeTurn.GetProtocolExtra() with { FreeTurnCallLink = CallLink });
        await SQLiteHelper.Instance.UpdateAsync(freeTurn);
        sub.AutoFastest = true;
        await SQLiteHelper.Instance.UpdateAsync(sub);
        config.IndexId = first.Single(p => p.Remarks == "a1").IndexId;

        // The same list again: new rows, the same choices.
        (await RefreshAsync(config, subId, messages)).Should().BeTrue();
        var second = await ServersAsync(subId);
        second.Select(p => p.Remarks).Should().Equal("a0", "a1", "a2", "Test server");
        second.Select(p => p.IndexId).Should().NotIntersectWith(first.Select(p => p.IndexId));
        (await AppManager.Instance.GetProfileItem(config.IndexId))!.Remarks.Should().Be("a1");
        second.Single(p => p.Remarks == "Test server").GetProtocolExtra().FreeTurnCallLink.Should().Be(CallLink);
        (await AppManager.Instance.GetSubItem(subId))!.AutoFastest.Should().BeTrue();

        // Bad answers: an "expired" text and a server error. Nothing changes but the count.
        var activeId = config.IndexId;
        server.Set("a", 200, "expired");
        (await RefreshAsync(config, subId, messages)).Should().BeFalse();
        server.Set("a", 503, "<html><body>Service unavailable</body></html>");
        (await RefreshAsync(config, subId, messages)).Should().BeFalse();
        (await ServersAsync(subId)).Select(p => p.IndexId).Should().Equal(second.Select(p => p.IndexId));
        config.IndexId.Should().Be(activeId);
        sub = (await AppManager.Instance.GetSubItem(subId))!;
        sub.FailedRefreshCount.Should().Be(2);
        sub.AutoFastest.Should().BeTrue();

        // The server in use is gone from the next list: the choice stays in this subscription.
        server.Set("a", 200, Body("a0", "a2", "a3"), RoutingHeaders());
        (await RefreshAsync(config, subId, messages)).Should().BeTrue();
        (await ServersAsync(subId)).Select(p => p.Remarks).Should().Equal("a0", "a2", "a3");
        var active = (await AppManager.Instance.GetProfileItem(config.IndexId))!;
        active.Subid.Should().Be(subId);
        messages.Should().Contain(string.Format(ResUI.SvoRayActiveServerReplacedNotice, active.Remarks));
        (await AppManager.Instance.GetSubItem(subId))!.FailedRefreshCount.Should().Be(0);
    }

    [Test]
    public async Task Refresh_OfOneSubscription_ShouldNotTouchAnother()
    {
        var (config, messages) = await SetUpAsync();
        await using var server = new SubscriptionServer();
        var subA = await AddSubscriptionAsync(server.UrlFor("a"));
        var subB = await AddSubscriptionAsync(server.UrlFor("b"));
        server.Set("a", 200, Body("a0", "a1"));
        server.Set("b", 200, Body("b0", "b1", "b2"));
        (await RefreshAsync(config, subA, messages)).Should().BeTrue();
        (await RefreshAsync(config, subB, messages)).Should().BeTrue();
        var serversB = await ServersAsync(subB);
        config.IndexId = serversB[1].IndexId;

        // A's provider breaks, then sends a different list: B keeps its rows and its selection.
        server.Set("a", 200, "expired");
        (await RefreshAsync(config, subA, messages)).Should().BeFalse();
        server.Set("a", 200, Body("a5"));
        (await RefreshAsync(config, subA, messages)).Should().BeTrue();

        (await ServersAsync(subA)).Select(p => p.Remarks).Should().Equal("a5");
        (await ServersAsync(subB)).Select(p => p.IndexId).Should().Equal(serversB.Select(p => p.IndexId));
        config.IndexId.Should().Be(serversB[1].IndexId);
        (await AppManager.Instance.GetSubItem(subB))!.FailedRefreshCount.Should().Be(0);
    }

    [Test]
    public async Task Refresh_WithExpiredAnswer_ShouldKeepRoutingTitleAndUsage()
    {
        var (config, messages) = await SetUpAsync();
        await using var server = new SubscriptionServer();
        var subId = await AddSubscriptionAsync(server.UrlFor("a"));

        var good = RoutingHeaders();
        good[SvoRaySubscriptionUsage.HeaderName] = "upload=1; download=2; total=1000";
        server.Set("a", 200, Body("a0", "a1"), good);
        (await RefreshAsync(config, subId, messages)).Should().BeTrue();
        var before = (await AppManager.Instance.GetSubItem(subId))!;
        before.RoutingProfile.Should().NotBeNull();
        before.UsageInfo.Should().NotBeNull();
        before.ProfileTitle.Should().Be("Provider");

        // An "expired" text with HTTP 200 and different headers: no servers, so no new metadata.
        var other = new Dictionary<string, string>
        {
            [SvoRaySubscriptionLabel.HeaderName] = "Expired page",
            [SvoRaySubscriptionUsage.HeaderName] = "upload=0; download=0; total=1",
        };
        server.Set("a", 200, "expired", other);
        (await RefreshAsync(config, subId, messages)).Should().BeFalse();

        var after = (await AppManager.Instance.GetSubItem(subId))!;
        after.RoutingProfile.Should().Be(before.RoutingProfile);
        after.UsageInfo.Should().Be(before.UsageInfo);
        after.ProfileTitle.Should().Be("Provider");
        after.FailedRefreshCount.Should().Be(1);
        (await ServersAsync(subId)).Select(p => p.Remarks).Should().Equal("a0", "a1");

        // A real list takes the new values again.
        server.Set("a", 200, Body("a0", "a1"), other);
        (await RefreshAsync(config, subId, messages)).Should().BeTrue();
        var renewed = (await AppManager.Instance.GetSubItem(subId))!;
        renewed.ProfileTitle.Should().Be("Expired page");
        renewed.RoutingProfile.Should().BeNull();
    }

    /// <summary>
    /// Answers HTTP requests on loopback with what the test set for the path's first segment;
    /// one connection per request, as the downloaders here use them.
    /// </summary>
    private sealed class SubscriptionServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cancellation = new();
        private readonly ConcurrentDictionary<string, (int Status, string Body, Dictionary<string, string> Headers)> _answers = new();
        private readonly Task _serverTask;

        public SubscriptionServer()
        {
            _listener.Start();
            _serverTask = ServeAsync();
        }

        public string UrlFor(string name) => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/{name}";

        public void Set(string name, int status, string body, Dictionary<string, string>? headers = null) =>
            _answers[name] = (status, body, headers ?? []);

        private async Task ServeAsync()
        {
            var token = _cancellation.Token;
            while (!token.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(token);
                // Each connection on its own, with a time limit: one the client opened and left
                // idle must not hold up the next request (that made the test slow and flaky in CI).
                _ = Task.Run(async () =>
                {
                    using (client)
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                    {
                        timeout.CancelAfter(TimeSpan.FromSeconds(10));
                        try
                        {
                            await AnswerAsync(client, timeout.Token);
                        }
                        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
                        {
                            // The client gave up on this connection, or it sat idle: the next one is served as usual.
                        }
                    }
                }, CancellationToken.None);
            }
        }

        private async Task AnswerAsync(TcpClient client, CancellationToken token)
        {
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            var requestLine = await reader.ReadLineAsync(token);
            if (requestLine is null)
            {
                return;
            }
            while (await reader.ReadLineAsync(token) is { Length: > 0 })
            {
            }

            var path = requestLine.Split(' ') is { Length: > 1 } parts ? parts[1].Trim('/').Split('/', '?')[0] : "";
            var (status, body, headers) = _answers.TryGetValue(path, out var answer)
                ? answer
                : (404, "not found", new Dictionary<string, string>());
            var bytes = Encoding.UTF8.GetBytes(body);
            var head = new StringBuilder($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Error")}\r\n");
            head.Append("Content-Type: text/plain; charset=utf-8\r\n");
            foreach (var (name, value) in headers)
            {
                head.Append($"{name}: {value}\r\n");
            }
            head.Append($"Content-Length: {bytes.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), token);
            if (!requestLine.StartsWith("HEAD ", StringComparison.Ordinal))
            {
                await stream.WriteAsync(bytes, token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _cancellation.CancelAsync();
            try
            {
                await _serverTask;
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                _listener.Stop();
                _cancellation.Dispose();
            }
        }
    }
}
