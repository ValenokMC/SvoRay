using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Models;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// What TUN configs do with the local network's own traffic and how large their packets are:
/// multicast and mDNS never reach the proxy, local ranges go direct, and the TUN MTU follows
/// SvoRayTunMtu in both cores.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayTunNetworkTests
{
    private static readonly string[] Multicast = ["224.0.0.0/3", "ff00::/8"];

    [Test]
    public void Xray_MulticastAndMdnsAreDroppedBeforeAnyRuleCanSendThemToTheProxy()
    {
        var cfg = JsonUtils.Deserialize<V2rayConfig>(Generate(ECoreType.Xray, SimpleScreenRules()))!;
        var rules = cfg.routing.rules;

        // Rules for the core's own DNS module (an inbound tag of their own) never see TUN traffic.
        var firstProxy = rules.FindIndex(r => (r.outboundTag == Global.ProxyTag || r.balancerTag is not null)
            && (r.inboundTag is null || r.inboundTag.Contains("tun")));
        var mdns = rules.FindIndex(r => r.outboundTag == Global.BlockTag && r.network == "udp"
            && (r.port?.Split(',').Contains("5353") ?? false) && (r.port?.Contains("137-139") ?? false));
        var multicast = rules.FindIndex(r => r.outboundTag == Global.BlockTag && r.ip is { } ip && Multicast.All(ip.Contains));

        firstProxy.Should().BeGreaterThan(-1, "the rule set sends something through the proxy");
        mdns.Should().BeInRange(0, firstProxy - 1, "mDNS and NetBIOS must be dropped before a proxy rule can take them");
        multicast.Should().BeInRange(0, firstProxy - 1, "multicast (SSDP, mDNS) and broadcast must never reach the server");
        rules.Should().Contain(r => r.outboundTag == Global.DirectTag && r.ip != null && r.ip.Contains("geoip:private"),
            "the LAN and link-local ranges go direct");
    }

    [Test]
    public void Singbox_MulticastAndMdnsAreRejectedBeforeAnyRuleCanSendThemToTheProxy()
    {
        var cfg = JsonUtils.Deserialize<SingboxConfig>(Generate(ECoreType.sing_box, SimpleScreenRules()))!;
        var rules = cfg.route.rules;

        var firstProxy = rules.FindIndex(r => r.outbound?.StartsWith(Global.ProxyTag, StringComparison.Ordinal) == true
            && (r.inbound is null || r.inbound.Contains("tun")));
        var mdns = rules.FindIndex(r => r.action == "reject" && r.network != null && r.network.Contains("udp")
            && r.port != null && r.port.Contains(5353) && r.port.Contains(137));
        var multicast = rules.FindIndex(r => r.action == "reject" && r.ip_cidr is { } ip && Multicast.All(ip.Contains));

        firstProxy.Should().BeGreaterThan(-1, "the rule set sends something through the proxy");
        mdns.Should().BeInRange(0, firstProxy - 1, "mDNS and NetBIOS must be rejected before a proxy rule can take them");
        multicast.Should().BeInRange(0, firstProxy - 1, "multicast (SSDP, mDNS) and broadcast must never reach the server");
        rules.Should().Contain(r => r.outbound == Global.DirectTag && r.ip_is_private == true,
            "the LAN and link-local ranges go direct");
    }

    [Test]
    [Arguments(1500, 1500)]
    [Arguments(1492, 1412)]
    [Arguments(1400, 1320)]
    public void TunMtu_ReachesBothCores(int adapterMtu, int expected)
    {
        var mtu = SvoRayTunMtu.For(adapterMtu);
        mtu.Should().Be(expected);

        var xray = JsonUtils.Deserialize<V2rayConfig>(Generate(ECoreType.Xray, "[]", mtu))!;
        xray.inbounds.Single(i => i.protocol == "tun").settings.MTU.Should().Be(expected);

        var singbox = JsonUtils.Deserialize<SingboxConfig>(Generate(ECoreType.sing_box, "[]", mtu))!;
        singbox.inbounds!.Single(i => i.type == "tun").mtu.Should().Be(expected);
    }

    /// <summary>The simple screen's rules as a connect builds them: game mode, a proxied range, the tail.</summary>
    private static string SimpleScreenRules()
    {
        var profile = SvoRayServerRouting.Parse("""
            {"RouteOrder":"block-proxy-direct","ProxyIp":["198.51.100.0/24"],"DirectIp":["203.0.113.0/24"]}
            """)!;
        var inputs = new SvoRayRoutingInputs
        {
            ServerProfile = profile,
            GeoSiteTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            GeoIpTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "private" },
            GameFolders = ["C:/Games/Library/"],
        };
        var settings = new SvoRayItem { Mode = ESvoRayMode.Tun, GameMode = true };
        return JsonUtils.Serialize(SvoRayRoutingHandler.BuildRules(settings, inputs), false);
    }

    private static string Generate(ECoreType core, string ruleSet, int mtu = SvoRayTunMtu.Default)
    {
        var config = CoreConfigTestFactory.CreateConfigWithTun(core, false);
        config.TunModeItem.Mtu = mtu;
        config.TunModeItem.Stack = "gvisor";
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var context = CoreConfigTestFactory.CreateContext(config, CoreConfigTestFactory.CreateVmessNode(core), core);
        context.RoutingItem.RuleSet = ruleSet;

        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue(result.Msg);
        return result.Data!.ToString()!;
    }
}
