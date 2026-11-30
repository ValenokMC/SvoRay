using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Models;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// In TUN mode the FreeTurn client's own traffic goes around the tunnel it carries, its DNS
/// included: sent to the core's DNS, whose remote server is reached through the proxy, a name
/// lookup of the client would wait on the client itself and the connection never came up.
/// </summary>
[NotInParallel([CoreConfigTestFactory.AppManagerConfigKey, "SvoRayFreeTurnManagerTests"])]
public class SvoRayFreeTurnTunRoutingTests
{
    private string _exe = string.Empty;

    [Before(Test)]
    public void SetUp()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "freeturn-tests");
        Directory.CreateDirectory(folder);
        _exe = Path.Combine(folder, $"svoray-freeturn-{Guid.NewGuid():N}.exe");
        File.WriteAllText(_exe, string.Empty);
        SvoRayFreeTurnManager.Instance.FindClientExe = () => _exe;
    }

    [After(Test)]
    public void TearDown()
    {
        SvoRayFreeTurnManager.Instance.FindClientExe = SvoRayFreeTurnManager.DefaultClientExe;
        File.Delete(_exe);
    }

    [Test]
    public void Xray_Tun_ShouldSendAllOfTheFreeTurnClientDirect_DnsIncluded()
    {
        var config = CoreConfigTestFactory.CreateConfigWithTun(ECoreType.Xray, enableIPv6Address: false);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.Xray);

        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue();
        var rules = JsonUtils.Deserialize<V2rayConfig>(result.Data!.ToString())!.routing.rules;
        var direct = rules.FindIndex(r => r.process?.SequenceEqual([_exe]) == true
            && r.outboundTag == Global.DirectTag && r.port is null);
        direct.Should().BeGreaterThanOrEqualTo(0);
        var firstDns = rules.FindIndex(r => r.outboundTag == Global.DnsOutboundTag);
        firstDns.Should().BeGreaterThan(direct, "the first matching rule wins, and the DNS rules would take its port 53");
        rules.Should().NotContain(r => r.outboundTag == Global.DnsOutboundTag && r.process != null && r.process.Contains(_exe));
    }

    [Test]
    public void Singbox_Tun_ShouldSendAllOfTheFreeTurnClientDirect_DnsIncluded()
    {
        var config = CoreConfigTestFactory.CreateConfigWithTun(ECoreType.sing_box, enableIPv6Address: false);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(ECoreType.sing_box);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.sing_box);

        var result = new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue();
        var rules = JsonUtils.Deserialize<SingboxConfig>(result.Data!.ToString())!.route.rules;
        var direct = rules.FindIndex(r => r.process_path?.SequenceEqual([_exe]) == true
            && r.outbound == Global.DirectTag && r.port is null);
        direct.Should().BeGreaterThanOrEqualTo(0);
        var firstHijack = rules.FindIndex(r => r.action == "hijack-dns");
        firstHijack.Should().BeGreaterThan(direct, "the first matching rule wins, and hijack-dns would take its port 53");
        rules.Should().NotContain(r => r.action == "hijack-dns" && r.process_path != null && r.process_path.Contains(_exe));
    }

    [Test]
    public void Xray_Tun_ShouldMatchProgramsOnlyForTheTunsOwnTraffic()
    {
        // Xray reads this machine's addresses at its first program lookup and keeps them a minute.
        // A lookup for SvoRay's own check through the proxy port, before the TUN adapter had its
        // address, made it miss every TUN connection for that minute, the FreeTurn client's too.
        var config = CoreConfigTestFactory.CreateConfigWithTun(ECoreType.Xray, enableIPv6Address: false);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.Xray);
        context.RoutingItem.RuleSet = GameRule();

        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue();
        var rules = JsonUtils.Deserialize<V2rayConfig>(result.Data!.ToString())!.routing.rules
            .Where(r => r.process?.Count > 0)
            .ToList();
        rules.Should().Contain(r => r.process!.Contains(_exe));
        rules.Should().Contain(r => r.process!.Contains("C:/Games/"));
        rules.Should().OnlyContain(r => r.inboundTag != null && r.inboundTag.SequenceEqual(new[] { "tun" }));
    }

    [Test]
    public void Xray_Proxy_ShouldKeepProgramRulesForEveryInbound()
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.Xray);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.Xray);
        context.RoutingItem.RuleSet = GameRule();

        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue();
        JsonUtils.Deserialize<V2rayConfig>(result.Data!.ToString())!.routing.rules
            .Should().Contain(r => r.process != null && r.process.Contains("C:/Games/") && r.inboundTag == null,
                "in proxy mode programs reach the core through its proxy port");
    }

    private static string GameRule() => JsonUtils.Serialize(new List<RulesItem>
    {
        new() { Id = "games", Process = ["C:/Games/"], OutboundTag = Global.DirectTag, Enabled = true },
    }, false);

    [Test]
    public void Tun_WithoutTheClient_ShouldHaveNoFreeTurnRule()
    {
        File.Delete(_exe);
        var config = CoreConfigTestFactory.CreateConfigWithTun(ECoreType.Xray, enableIPv6Address: false);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.Xray);

        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue();
        JsonUtils.Deserialize<V2rayConfig>(result.Data!.ToString())!.routing.rules
            .Should().NotContain(r => r.process != null && r.process.Contains(_exe));
    }
}
