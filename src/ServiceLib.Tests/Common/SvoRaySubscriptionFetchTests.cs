using ServiceLib.Tests.CoreConfig;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The order a subscription is fetched in, and the routing rule that keeps its host on the
/// proxy in both cores' configs.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRaySubscriptionFetchTests
{
    private static readonly IWebProxy FakeProxy = new WebProxy("socks5://127.0.0.1:1");

    private static DownloadStringResult Answer(string body) =>
        new(body, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    private static async Task<(DownloadStringResult? Result, List<string> Calls, int Resolves)> RunAsync(
        IWebProxy? proxy, Func<bool, DownloadStringResult?> answer, Func<int, IWebProxy?>? lateProxy = null)
    {
        var calls = new List<string>();
        var resolves = 0;
        var result = await SvoRaySubscriptionFetch.FetchAsync(
            () =>
            {
                resolves++;
                return Task.FromResult(resolves == 1 ? proxy : lateProxy?.Invoke(resolves));
            },
            p =>
            {
                var viaProxy = p is not null;
                calls.Add(viaProxy ? "proxy" : "direct");
                return Task.FromResult(answer(viaProxy));
            });
        return (result, calls, resolves);
    }

    [Test]
    public async Task Fetch_WhenProxyFails_ShouldFallBackToDirect()
    {
        var (result, calls, _) = await RunAsync(FakeProxy, viaProxy => viaProxy ? null : Answer("servers"));

        result!.Content.Should().Be("servers");
        calls.Should().Equal("proxy", "direct");
    }

    [Test]
    public async Task Fetch_WhenProxyWorks_ShouldNotGoDirect()
    {
        var (result, calls, _) = await RunAsync(FakeProxy, viaProxy => viaProxy ? Answer("servers") : null);

        result!.Content.Should().Be("servers");
        calls.Should().Equal("proxy");
    }

    [Test]
    public async Task Fetch_WithoutProxy_ShouldGoDirectAndTryTheProxyLateOnlyIfItCameUp()
    {
        var (blocked, blockedCalls, _) = await RunAsync(null, viaProxy => viaProxy ? Answer("servers") : null,
            _ => FakeProxy);
        blocked!.Content.Should().Be("servers");
        blockedCalls.Should().Equal("direct", "proxy");

        var (none, noneCalls, resolves) = await RunAsync(null, _ => null);
        none.Should().BeNull();
        noneCalls.Should().Equal("direct");
        resolves.Should().Be(2);
    }

    [Test]
    public async Task Fetch_WhenProxyTriedFirst_ShouldNotTryItAgain()
    {
        var (result, calls, resolves) = await RunAsync(FakeProxy, _ => null, _ => FakeProxy);

        result.Should().BeNull();
        calls.Should().Equal("proxy", "direct");
        resolves.Should().Be(1);
    }

    [Test]
    public void HostMatchers_ShouldTakeValidHostsOnly()
    {
        var subs = new List<SubItem>
        {
            new() { Url = "https://Provider.example.com/sub/token", MoreUrl = "https://more.example.com/x, not a url" },
            new() { Url = "https://provider.example.com/other" },
            new() { Url = "http://203.0.113.5/sub" },
            new() { Url = "http://[2001:db8::1]/sub" },
            new() { Url = "https://localhost/sub" },
            new() { Url = "ftp://files.example.com/sub" },
            new() { Url = "https://bad_host!.example.com/sub" },
            new() { Url = "" },
        };

        SvoRaySubscriptionFetch.HostMatchers(subs)
            .Should().Equal("domain:provider.example.com", "domain:more.example.com");
        SvoRaySubscriptionFetch.HostMatchers(null).Should().BeEmpty();
    }

    private static List<RulesItem> DirectRussiaList() =>
    [
        new() { OutboundTag = Global.DirectTag, Domain = ["domain:ru"] },
    ];

    [Test]
    public void XrayConfig_ShouldSendSubscriptionHostsThroughTheProxyBeforeDirectRules()
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.Xray);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.Xray) with
        {
            SubscriptionProxyHosts = ["domain:provider.example.ru"],
        };
        context.RoutingItem!.RuleSet = JsonUtils.Serialize(DirectRussiaList(), false);

        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        var rules = JsonUtils.Deserialize<V2rayConfig>(result.Data!.ToString())!.routing.rules;
        var proxyIndex = rules.FindIndex(r => r.outboundTag == Global.ProxyTag
            && r.domain != null && r.domain.Contains("domain:provider.example.ru"));
        var directIndex = rules.FindIndex(r => r.outboundTag == Global.DirectTag
            && r.domain != null && r.domain.Contains("domain:ru"));
        proxyIndex.Should().BeGreaterThanOrEqualTo(0);
        directIndex.Should().BeGreaterThan(proxyIndex);
    }

    [Test]
    public void XrayConfig_WithoutSubscriptionHosts_ShouldAddNoRule()
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.Xray);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.Xray);
        context.RoutingItem!.RuleSet = JsonUtils.Serialize(DirectRussiaList(), false);

        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        var rules = JsonUtils.Deserialize<V2rayConfig>(result.Data!.ToString())!.routing.rules;
        rules.Should().NotContain(r => r.outboundTag == Global.ProxyTag && r.domain != null);
    }

    [Test]
    public void SingboxConfig_ShouldSendSubscriptionHostsThroughTheProxyBeforeDirectRules()
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.sing_box);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateSocksNode(ECoreType.sing_box);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.sing_box) with
        {
            SubscriptionProxyHosts = ["domain:provider.example.ru"],
        };
        context.RoutingItem!.RuleSet = JsonUtils.Serialize(DirectRussiaList(), false);

        var result = new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        var rules = JsonUtils.Deserialize<SingboxConfig>(result.Data!.ToString())!.route.rules;
        var proxyIndex = rules.FindIndex(r => r.outbound == Global.ProxyTag
            && r.domain_suffix != null && r.domain_suffix.Contains("provider.example.ru"));
        var directIndex = rules.FindIndex(r => r.outbound == Global.DirectTag
            && r.domain_suffix != null && r.domain_suffix.Contains("ru"));
        proxyIndex.Should().BeGreaterThanOrEqualTo(0);
        directIndex.Should().BeGreaterThan(proxyIndex);
    }

    [Test]
    public void SingboxConfig_WithoutSubscriptionHosts_ShouldAddNoRule()
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.sing_box);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateSocksNode(ECoreType.sing_box);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.sing_box);
        context.RoutingItem!.RuleSet = JsonUtils.Serialize(DirectRussiaList(), false);

        var result = new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        var rules = JsonUtils.Deserialize<SingboxConfig>(result.Data!.ToString())!.route.rules;
        rules.Should().NotContain(r => r.outbound == Global.ProxyTag && r.domain_suffix != null);
    }
}
