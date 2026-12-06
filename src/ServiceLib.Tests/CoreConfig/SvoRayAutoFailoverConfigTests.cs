using System.Text.Json.Nodes;
using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Manager;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The core's own failover for a subscription with "Auto (fastest)" on (<see cref="SvoRayAutoFailover"/>):
/// the configs both cores get, the rules pointed at the balancer or group, that the rest stays a
/// switch in place, and that nothing changes with the automatic choice off.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayAutoFailoverConfigTests
{
    private const string SubId = "sub-1";

    [Test]
    [Arguments(ECoreType.Xray, false)]
    [Arguments(ECoreType.Xray, true)]
    [Arguments(ECoreType.sing_box, false)]
    [Arguments(ECoreType.sing_box, true)]
    public async Task AutoOff_ConfigIsByteForByteTheSame(ECoreType core, bool tun)
    {
        var (config, servers) = Setup(core, tun);

        var before = Generate(core, await BuildContext(config, servers, servers[1], core, autoFailover: null));
        var off = Generate(core, await BuildContext(config, servers, servers[1], core, autoFailover: false));

        off.Should().Be(before);
        off.Should().NotContain(SvoRayAutoFailover.StandbyPrefix)
            .And.NotContain("observatory")
            .And.NotContain("urltest")
            .And.NotContain(SvoRayAutoFailover.SingboxSelectorTag);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Xray_AutoOn_ProxyRulesGoToTheBalancer(bool tun)
    {
        var (config, servers) = Setup(ECoreType.Xray, tun);
        var off = Parse(Generate(ECoreType.Xray, await BuildContext(config, servers, servers[1], ECoreType.Xray, false)));
        var on = Parse(Generate(ECoreType.Xray, await BuildContext(config, servers, servers[1], ECoreType.Xray, true)));

        var standbyTags = Outbounds(on).Select(o => (string)o["tag"]!).Where(t => t.StartsWith(SvoRayAutoFailover.StandbyPrefix)).ToList();
        standbyTags.Should().Equal("svoray-standby-1", "svoray-standby-2", "svoray-standby-3");
        Outbounds(on).Count(o => ((string)o["tag"]!).StartsWith(Global.ProxyTag)).Should().Be(1);

        var observatory = on["observatory"]!.AsObject();
        Strings(observatory["subjectSelector"]).Should().Equal(Global.ProxyTag, SvoRayAutoFailover.StandbyPrefix);
        ((string)observatory["probeUrl"]!).Should().Be(config.SpeedTestItem.SpeedPingTestUrl);
        ((string)observatory["probeInterval"]!).Should().Be("30s");

        var balancer = on["routing"]!["balancers"]!.AsArray().Single()!.AsObject();
        ((string)balancer["tag"]!).Should().Be(SvoRayAutoFailover.XrayBalancerTag);
        ((string)balancer["fallbackTag"]!).Should().Be(Global.ProxyTag);
        ((string)balancer["strategy"]!["type"]!).Should().Be("leastLoad");
        ((string)balancer["strategy"]!["settings"]!["costs"]![0]!["match"]!).Should().Be("^svoray-standby-");

        // Every rule that went to the proxy goes to the balancer, the others are untouched, and
        // what no rule matches ends at the balancer too.
        var offRules = Rules(off);
        var onRules = Rules(on);
        offRules.Should().Contain(r => (string?)r["outboundTag"] == Global.ProxyTag);
        onRules.Should().NotContain(r => (string?)r["outboundTag"] == Global.ProxyTag);
        onRules.Should().HaveCount(offRules.Count + 1);
        for (var i = 0; i < offRules.Count; i++)
        {
            var expected = offRules[i].DeepClone().AsObject();
            if ((string?)expected["outboundTag"] == Global.ProxyTag)
            {
                expected.Remove("outboundTag");
                expected["balancerTag"] = SvoRayAutoFailover.XrayBalancerTag;
            }
            JsonNode.DeepEquals(onRules[i], expected).Should().BeTrue($"rule {i}: {onRules[i].ToJsonString()}");
        }
        ((string?)onRules[^1]["balancerTag"]).Should().Be(SvoRayAutoFailover.XrayBalancerTag);
        onRules[^1].Count.Should().Be(3, "type, the catch-all match and the balancer");
    }

    [Test]
    public async Task Xray_StandbyIsTheOutboundASwitchToThatServerWouldGet()
    {
        var (config, servers) = Setup(ECoreType.Xray, tun: true);
        var on = Parse(Generate(ECoreType.Xray, await BuildContext(config, servers, servers[3], ECoreType.Xray, true)));

        for (var i = 0; i < 3; i++)
        {
            var alone = Parse(Generate(ECoreType.Xray, await BuildContext(config, servers, servers[i], ECoreType.Xray, false)));
            var proxy = Outbounds(alone).Single(o => (string?)o["tag"] == Global.ProxyTag).DeepClone().AsObject();
            proxy["tag"] = SvoRayAutoFailover.StandbyTag(i);
            var standby = Outbounds(on).Single(o => (string?)o["tag"] == SvoRayAutoFailover.StandbyTag(i));
            JsonNode.DeepEquals(standby, proxy).Should().BeTrue(standby.ToJsonString());
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Xray_AutoOn_StaysASwitchInPlace(bool tun)
    {
        var (config, servers) = Setup(ECoreType.Xray, tun);
        var first = CoreSwitchPlanner.ReadXrayShape(Generate(ECoreType.Xray, await BuildContext(config, servers, servers[0], ECoreType.Xray, true)));
        var last = CoreSwitchPlanner.ReadXrayShape(Generate(ECoreType.Xray, await BuildContext(config, servers, servers[3], ECoreType.Xray, true)));

        first.Should().NotBeNull("the failover's balancer is the one balancer a switch in place allows");
        last.Should().NotBeNull();
        last!.Fingerprint.Should().Be(first!.Fingerprint);
        last.Selection.Should().Contain("d.example.com");
        CoreSwitchPlanner.Decide(new RunningCoreState(ECoreType.Xray, first), true, ECoreType.Xray, false, last)
            .Should().Be(ECoreSwitchKind.HotSwitch);
    }

    [Test]
    public async Task Xray_FinalFragment_KeepsTheSingleServer()
    {
        var (config, servers) = Setup(ECoreType.Xray, tun: false);
        config.CoreBasicItem.EnableFinalFragment = true;
        var off = Generate(ECoreType.Xray, await BuildContext(config, servers, servers[1], ECoreType.Xray, false));
        var on = Generate(ECoreType.Xray, await BuildContext(config, servers, servers[1], ECoreType.Xray, true));

        on.Should().Be(off);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Singbox_AutoOn_GroupTakesTheProxyTag(bool tun)
    {
        var (config, servers) = Setup(ECoreType.sing_box, tun);
        var off = Parse(Generate(ECoreType.sing_box, await BuildContext(config, servers, servers[1], ECoreType.sing_box, false)));
        var on = Parse(Generate(ECoreType.sing_box, await BuildContext(config, servers, servers[1], ECoreType.sing_box, true)));

        var group = Outbounds(on).Single(o => (string?)o["tag"] == Global.ProxyTag);
        ((string)group["type"]!).Should().Be("urltest");
        Strings(group["outbounds"]).Should().Equal(SvoRayAutoFailover.SingboxSelectorTag, "proxy-1", "proxy-2", "proxy-3");
        ((string)group["url"]!).Should().Be(config.SpeedTestItem.SpeedPingTestUrl);
        ((int)group["tolerance"]!).Should().Be(SvoRayAutoFailover.SingboxTolerance);
        ((bool)group["interrupt_exist_connections"]!).Should().BeFalse();

        var selector = Outbounds(on).Single(o => (string?)o["tag"] == SvoRayAutoFailover.SingboxSelectorTag);
        var offSelector = Outbounds(off).Single(o => (string?)o["tag"] == Global.ProxyTag).DeepClone().AsObject();
        offSelector["tag"] = SvoRayAutoFailover.SingboxSelectorTag;
        JsonNode.DeepEquals(selector, offSelector).Should().BeTrue("the selector itself is unchanged");

        // Apart from the group and the renamed selector, the config is the same: every rule and
        // DNS server that named the proxy now reaches the group under the same tag.
        var rest = on.DeepClone().AsObject();
        var outbounds = rest["outbounds"]!.AsArray();
        outbounds.Remove(outbounds.Single(o => (string?)o!["tag"] == Global.ProxyTag));
        outbounds.Single(o => (string?)o!["tag"] == SvoRayAutoFailover.SingboxSelectorTag)!["tag"] = Global.ProxyTag;
        JsonNode.DeepEquals(rest, off).Should().BeTrue();
    }

    [Test]
    public async Task Singbox_AutoOn_StaysASwitchInPlace()
    {
        var (config, servers) = Setup(ECoreType.sing_box, tun: true);
        var first = CoreSwitchPlanner.ReadSingboxShape(Generate(ECoreType.sing_box, await BuildContext(config, servers, servers[0], ECoreType.sing_box, true)));
        var last = CoreSwitchPlanner.ReadSingboxShape(Generate(ECoreType.sing_box, await BuildContext(config, servers, servers[3], ECoreType.sing_box, true)));

        first.Should().NotBeNull();
        last.Should().NotBeNull();
        last!.Fingerprint.Should().Be(first!.Fingerprint);
        last.SelectorTag.Should().Be(SvoRayAutoFailover.SingboxSelectorTag);
        last.HasFailoverGroup.Should().BeTrue();
        last.Selection.Should().Be("proxy-4");
        CoreSwitchPlanner.Decide(new RunningCoreState(ECoreType.sing_box, first), true, ECoreType.sing_box, false, last)
            .Should().Be(ECoreSwitchKind.HotSwitch);
    }

    [Test]
    public void GroupFollowsSelection_OnlyThroughTheSelectorOrTheSameServer()
    {
        var shape = new CoreConfigShape("f", "proxy-4", SvoRayAutoFailover.SingboxSelectorTag);

        CoreSwitchPlanner.GroupFollowsSelection(shape, SvoRayAutoFailover.SingboxSelectorTag).Should().BeTrue();
        CoreSwitchPlanner.GroupFollowsSelection(shape, "proxy-4").Should().BeTrue();
        CoreSwitchPlanner.GroupFollowsSelection(shape, "proxy-2").Should().BeFalse();
        CoreSwitchPlanner.GroupFollowsSelection(shape, null).Should().BeFalse();
        CoreSwitchPlanner.GroupFollowsSelection(new CoreConfigShape("f", "proxy-4"), null).Should().BeTrue("no group: nothing to follow");
    }

    [Test]
    [Arguments(ECoreType.Xray)]
    [Arguments(ECoreType.sing_box)]
    public async Task Members_NameEveryServerTheCoreCanReport(ECoreType core)
    {
        var (config, servers) = Setup(core, tun: false);
        var context = await BuildContext(config, servers, servers[3], core, true);

        var members = SvoRayAutoFailover.Members(context);

        if (core == ECoreType.Xray)
        {
            members.Should().BeEquivalentTo(new Dictionary<string, string>
            {
                [Global.ProxyTag] = "d", ["svoray-standby-1"] = "a", ["svoray-standby-2"] = "b", ["svoray-standby-3"] = "c",
            });
        }
        else
        {
            members.Should().BeEquivalentTo(new Dictionary<string, string>
            {
                ["proxy-1"] = "a", ["proxy-2"] = "b", ["proxy-3"] = "c", ["proxy-4"] = "d",
            });
        }
        SvoRayAutoFailover.Members(context with { AutoFailover = false }).Should().BeEmpty();
    }

    [Test]
    public void Applies_NeverToWireGuardOrASingleServer()
    {
        var (config, servers) = Setup(ECoreType.Xray, tun: false);
        var context = CoreConfigTestFactory.CreateContext(config, servers[0], ECoreType.Xray);

        SvoRayAutoFailover.Applies(ServerSwitchCandidates.WithCandidates(context, [.. servers], autoFailover: true)).Should().BeTrue();
        SvoRayAutoFailover.Applies(ServerSwitchCandidates.WithCandidates(context, [servers[0]], autoFailover: true)).Should().BeFalse();
        servers[0].ConfigType = EConfigType.WireGuard;
        SvoRayAutoFailover.Applies(ServerSwitchCandidates.WithCandidates(context, [.. servers], autoFailover: true)).Should().BeFalse();
    }

    [Test]
    public void ProbeInterval_IsLongerOnAMeteredConnection()
    {
        SvoRayAutoFailover.ProbeIntervalText(false).Should().Be("30s");
        SvoRayAutoFailover.ProbeIntervalText(true).Should().Be("2m");
    }

    private static (Config Config, ProfileItem[] Servers) Setup(ECoreType core, bool tun)
    {
        var config = CoreConfigTestFactory.CreateConfig(core);
        config.TunModeItem.EnableTun = tun;
        CoreConfigTestFactory.BindAppManagerConfig(config);
        return (config,
        [
            Server("a", "a.example.com", core), Server("b", "b.example.com", core),
            Server("c", "c.example.com", core), Server("d", "d.example.com", core),
        ]);
    }

    private static ProfileItem Server(string id, string address, ECoreType core)
    {
        var node = CoreConfigTestFactory.CreateVmessNode(core, id, $"server {id}");
        node.Address = address;
        node.Subid = SubId;
        node.Password = "00000000-0000-0000-0000-000000000000";
        return node;
    }

    /// <summary>The same steps as a reload; <paramref name="autoFailover"/> null leaves the flag out entirely.</summary>
    private static async Task<CoreConfigContext> BuildContext(Config config, ProfileItem[] servers, ProfileItem selected,
        ECoreType core, bool? autoFailover)
    {
        var context = CoreConfigTestFactory.CreateContext(config, selected, core);
        await CoreConfigContextBuilder.ResolveNodeAsync(context, selected, false);
        var candidates = ServerSwitchCandidates.Select(selected, servers, _ => core);
        foreach (var candidate in candidates.Where(c => c.IndexId != selected.IndexId))
        {
            await CoreConfigContextBuilder.ResolveNodeAsync(context, candidate, false);
        }
        return autoFailover is null
            ? ServerSwitchCandidates.WithCandidates(context, candidates)
            : ServerSwitchCandidates.WithCandidates(context, candidates, autoFailover.Value);
    }

    private static string Generate(ECoreType core, CoreConfigContext context)
    {
        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        return result.Data!.ToString()!;
    }

    private static JsonObject Parse(string json) => JsonNode.Parse(json)!.AsObject();

    private static List<JsonObject> Outbounds(JsonObject root) => root["outbounds"]!.AsArray().Select(o => o!.AsObject()).ToList();

    private static List<JsonObject> Rules(JsonObject root) => root["routing"]!["rules"]!.AsArray().Select(r => r!.AsObject()).ToList();

    private static List<string?> Strings(JsonNode? array) => array!.AsArray().Select(n => (string?)n).ToList();
}
