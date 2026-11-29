using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Manager;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig.V2ray;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// "Automatically the fastest server" adds no config of its own: a move is the ordinary server
/// switch. These check that for a subscription that mixes VLESS (xhttp, Reality) and Hysteria2,
/// all run by Xray, with every server's address kept past the tunnel as PrepareAsync writes it
/// when the choice is on, a move between any two servers is a switch inside the running core -
/// the config differs only in the proxy outbound - and not a restart.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayAutoServerConfigTests
{
    private const string SubId = "sub-auto";

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MixedSubscription_MovesInsideTheRunningXray(bool tun)
    {
        var (config, servers) = Setup(tun);

        var candidates = SvoRayAutoServer.Candidates(SubId, servers);
        candidates.Should().HaveCount(3);
        ServerSwitchCandidates.Select(servers[0], servers, _ => ECoreType.Xray).Should().HaveCount(3,
            "Xray runs VLESS xhttp, Reality and Hysteria2 alike, so all of them can be switched to in place");

        var shapes = new List<CoreConfigShape>();
        foreach (var selected in servers)
        {
            var shape = CoreSwitchPlanner.ReadXrayShape(Generate(await BuildContext(config, servers, selected)));
            shape.Should().NotBeNull($"the config for {selected.IndexId} must be switchable");
            shapes.Add(shape!);
        }

        shapes.Select(s => s.Fingerprint).Distinct().Should().ContainSingle(
            "everything but the proxy outbound - TUN's routes included - must be the same for every server");
        shapes.Select(s => s.Selection).Distinct().Should().HaveCount(3);
    }

    [Test]
    public async Task Tun_KeepsEveryServerOfTheSubscriptionOutOfTheTunnel()
    {
        var (config, servers) = Setup(tun: true);

        var json = Generate(await BuildContext(config, servers, servers[2]));

        // Xray's TUN routes the whole internet minus the excluded hosts: none of the three
        // addresses may be inside what it routes, so none of the servers is sent into itself.
        var cfg = JsonUtils.Deserialize<V2rayConfig>(json)!;
        var tunJson = JsonUtils.Serialize(cfg.inbounds.First(i => i.protocol == "tun"));
        RoutedNetworks(tunJson).Should().NotBeEmpty("with exclusions TUN lists the networks it routes");
        foreach (var route in config.TunModeItem.RouteExcludeAddress)
        {
            var host = IPAddress.Parse(route.Split('/')[0]);
            RoutedNetworks(tunJson).Should().NotContain(net => net.Contains(host), $"{host} must stay out of the tunnel");
        }
    }

    private static List<IPNetwork> RoutedNetworks(string tunJson)
    {
        return Regex.Matches(tunJson, @"\d+\.\d+\.\d+\.\d+/\d+")
            .Select(m => IPNetwork.Parse(m.Value))
            .ToList();
    }

    private static (Config Config, ProfileItem[] Servers) Setup(bool tun)
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.Xray);
        config.TunModeItem.EnableTun = tun;
        var servers = new[]
        {
            Vless("xhttp", "198.51.100.11", nameof(ETransport.xhttp), Global.StreamSecurity),
            Vless("reality", "198.51.100.12", nameof(ETransport.raw), Global.StreamSecurityReality),
            Hysteria2("hy2", "198.51.100.13"),
        };
        // What PrepareAsync writes with the choice on: every server the choice may move to.
        config.TunModeItem.RouteExcludeAddress = servers
            .SelectMany(s => SvoRayAutoServer.HostsToKeep(s, new SubItem { Id = SubId, AutoFastest = true }, servers))
            .Distinct()
            .Select(host => $"{host}/32")
            .ToList();
        CoreConfigTestFactory.BindAppManagerConfig(config);
        return (config, servers);
    }

    private static ProfileItem Vless(string id, string address, string network, string security)
    {
        var node = new ProfileItem
        {
            IndexId = id,
            ConfigType = EConfigType.VLESS,
            CoreType = ECoreType.Xray,
            Remarks = $"server {id}",
            Address = address,
            Port = 443,
            Password = "00000000-0000-0000-0000-000000000001",
            Network = network,
            StreamSecurity = security,
            Sni = "www.example.com",
            Fingerprint = "chrome",
            Subid = SubId,
        };
        if (security == Global.StreamSecurityReality)
        {
            node.PublicKey = "T2uR5ZmQqA1bC3dE4fG5hI6jK7lM8nO9pQ0rS1tU2vW";
            node.ShortId = "0123abcd";
        }
        node.SetProtocolExtra(node.GetProtocolExtra() with { Flow = string.Empty });
        return node;
    }

    private static ProfileItem Hysteria2(string id, string address)
    {
        return new ProfileItem
        {
            IndexId = id,
            ConfigType = EConfigType.Hysteria2,
            CoreType = ECoreType.Xray,
            Remarks = $"server {id}",
            Address = address,
            Port = 8443,
            Password = "test-password",
            StreamSecurity = Global.StreamSecurity,
            Sni = "www.example.com",
            Subid = SubId,
        };
    }

    /// <summary>The same steps as a reload (see XrayServerSwitchTests).</summary>
    private static async Task<CoreConfigContext> BuildContext(Config config, ProfileItem[] servers, ProfileItem selected)
    {
        var context = CoreConfigTestFactory.CreateContext(config, selected, ECoreType.Xray);
        await CoreConfigContextBuilder.ResolveNodeAsync(context, selected, false);
        var candidates = ServerSwitchCandidates.Select(selected, servers, _ => ECoreType.Xray);
        foreach (var candidate in candidates.Where(c => c.IndexId != selected.IndexId))
        {
            await CoreConfigContextBuilder.ResolveNodeAsync(context, candidate, false);
        }
        return ServerSwitchCandidates.WithCandidates(context, candidates);
    }

    private static string Generate(CoreConfigContext context)
    {
        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        return result.Data!.ToString()!;
    }
}
