using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Handler;
using ServiceLib.Models;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The domain list switched off (<see cref="ESvoRayRoutingMode.ListOff"/>): the list is kept but
/// no rule comes from it, while the server's rules, game mode and SvoRay's own rules stay and
/// everything else goes through the VPN, in the rule set and in both cores.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayRoutingListOffTests
{
    private const string Listed = "mine.example";
    private const string GameFolder = "C:/Program Files (x86)/Steam/";

    private static SvoRayServerRoutingProfile Profile() => new()
    {
        RouteOrder = "block-proxy-direct",
        BlockSites = ["domain:ads.example"],
        ProxySites = ["domain:discord.com"],
        DirectSites = ["domain:bank.example"],
        DirectIp = ["203.0.113.0/24"],
        Rules = [new SvoRayServerRule { Outbound = Global.DirectTag, Domain = ["domain:pay.example"], Port = "443" }],
    };

    private static SvoRayRoutingInputs Inputs() => new()
    {
        ServerProfile = Profile(),
        GameFolders = [GameFolder],
    };

    private static SvoRayItem Settings(ESvoRayRoutingMode mode) => new()
    {
        RoutingMode = mode,
        GameMode = true,
        Mode = ESvoRayMode.Tun,
        RuleDomains = [Listed, "other.example"],
    };

    [Test]
    public void BuildRules_ShouldLeaveTheListOut_AndKeepEverythingElse()
    {
        var rules = SvoRayRoutingHandler.BuildRules(Settings(ESvoRayRoutingMode.ListOff), Inputs());

        rules.SelectMany(r => r.Domain ?? []).Should().NotContain(d => d.Contains(Listed) || d.Contains("other.example"));
        rules[0].Process.Should().Contain(GameFolder, "game mode still comes first");
        rules.Should().Contain(r => r.OutboundTag == Global.BlockTag && r.Domain != null && r.Domain.Contains("domain:ads.example"));
        rules.Should().Contain(r => r.OutboundTag == Global.ProxyTag && r.Domain != null && r.Domain.Contains("domain:discord.com"));
        rules.Should().Contain(r => r.OutboundTag == Global.DirectTag && r.Domain != null && r.Domain.Contains("domain:bank.example"));
        rules.Should().Contain(r => r.OutboundTag == Global.DirectTag && r.Domain != null && r.Domain.Contains("domain:pay.example") && r.Port == "443");
        rules.Should().Contain(r => r.OutboundTag == Global.DirectTag && r.Ip != null && r.Ip.Contains("geoip:private"));
        rules.Should().Contain(r => r.OutboundTag == Global.DirectTag && r.Domain != null && r.Domain.Contains("geosite:private"));

        var last = rules.Last();
        last.OutboundTag.Should().Be(Global.ProxyTag, "everything the server does not route goes through the VPN");
        last.Port.Should().Be("0-65535");
        rules[^2].Should().Match<RulesItem>(r => r.OutboundTag == Global.BlockTag && r.Network == "udp" && r.Port == "443",
            "QUIC on the tunnel is refused as in the bypass mode");
    }

    /// <summary>Off is the bypass mode with nothing listed, whatever the list holds.</summary>
    [Test]
    public void BuildRules_ShouldMatchTheBypassModeWithAnEmptyList()
    {
        var off = SvoRayRoutingHandler.BuildRules(Settings(ESvoRayRoutingMode.ListOff), Inputs());
        var emptyBypass = Settings(ESvoRayRoutingMode.BypassListed);
        emptyBypass.RuleDomains = [];

        JsonUtils.Serialize(off, false)
            .Should().Be(JsonUtils.Serialize(SvoRayRoutingHandler.BuildRules(emptyBypass, Inputs()), false));
    }

    [Test]
    public void BuildRules_ShouldUseTheKeptListAgainOnceSwitchedBack()
    {
        var settings = Settings(ESvoRayRoutingMode.ListOff);
        SvoRayRoutingHandler.BuildRules(settings, Inputs())
            .SelectMany(r => r.Domain ?? []).Should().NotContain($"domain:{Listed}");

        settings.RoutingMode = ESvoRayRoutingMode.BypassListed;
        SvoRayRoutingHandler.BuildRules(settings, Inputs())
            .Should().Contain(r => r.OutboundTag == Global.DirectTag && r.Domain != null && r.Domain.Contains($"domain:{Listed}"));

        settings.RoutingMode = ESvoRayRoutingMode.ProxyListed;
        SvoRayRoutingHandler.BuildRules(settings, Inputs())
            .Should().Contain(r => r.OutboundTag == Global.ProxyTag && r.Domain != null && r.Domain.Contains($"domain:{Listed}"));
    }

    [Test]
    public void RestViaVpn_ShouldBeFalseOnlyForTheOnlyListedMode()
    {
        SvoRayRoutingHandler.RestViaVpn(ESvoRayRoutingMode.BypassListed).Should().BeTrue();
        SvoRayRoutingHandler.RestViaVpn(ESvoRayRoutingMode.ListOff).Should().BeTrue();
        SvoRayRoutingHandler.RestViaVpn(ESvoRayRoutingMode.ProxyListed).Should().BeFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void XrayConfig_ShouldCarryNoListRule_AndEndInTheProxy(bool tun)
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.Xray);
        config.TunModeItem.EnableTun = tun;
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.Xray);
        context.RoutingItem.RuleSet = JsonUtils.Serialize(
            SvoRayRoutingHandler.BuildRules(Settings(ESvoRayRoutingMode.ListOff), Inputs()), false);

        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        var content = result.Data!.ToString()!;
        content.Should().NotContain(Listed).And.NotContain("other.example");
        var rules = JsonUtils.Deserialize<V2rayConfig>(content)!.routing.rules;
        rules.Should().Contain(r => r.outboundTag == Global.ProxyTag && r.domain != null && r.domain.Contains("domain:discord.com"));
        rules.Should().Contain(r => r.outboundTag == Global.DirectTag && r.domain != null && r.domain.Contains("domain:bank.example"));
        rules.Should().Contain(r => r.outboundTag == Global.DirectTag && r.ip != null && r.ip.Contains("geoip:private"));
        rules.Should().Contain(r => r.outboundTag == Global.DirectTag && r.process != null && r.process.Contains(GameFolder));
        rules.Last(r => r.outboundTag != null).outboundTag.Should().Be(Global.ProxyTag);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void SingboxConfig_ShouldCarryNoListRule_AndEndInTheProxy(bool tun)
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.sing_box);
        config.TunModeItem.EnableTun = tun;
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateSocksNode(ECoreType.sing_box);
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.sing_box);
        context.RoutingItem.RuleSet = JsonUtils.Serialize(
            SvoRayRoutingHandler.BuildRules(Settings(ESvoRayRoutingMode.ListOff), Inputs()), false);

        var result = new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        var content = result.Data!.ToString()!;
        content.Should().NotContain(Listed).And.NotContain("other.example");
        var route = JsonUtils.Deserialize<SingboxConfig>(content)!.route;
        route.final.Should().Be(Global.ProxyTag);
        route.rules.Should().Contain(r => r.outbound == Global.ProxyTag && r.domain_suffix != null && r.domain_suffix.Contains("discord.com"));
        route.rules.Should().Contain(r => r.outbound == Global.DirectTag && r.domain_suffix != null && r.domain_suffix.Contains("bank.example"));
        route.rules.Should().Contain(r => r.outbound == Global.DirectTag && r.ip_is_private == true);
        route.rules.Last(r => r.outbound != null).outbound.Should().Be(Global.ProxyTag);
    }
}
