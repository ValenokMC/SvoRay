using System.Net;
using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Models;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>On a network with IPv6, TUN without an IPv6 address must not hand out IPv6 addresses.</summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayTunIPv6Tests
{
    [Test]
    // TUN, IPv6 address in the tunnel, IPv6 on the network, server only on IPv6 -> addresses hidden
    [Arguments(true, false, true, false, true)]
    [Arguments(false, false, true, false, false)]
    [Arguments(true, true, true, false, false)]
    [Arguments(true, false, false, false, false)]
    [Arguments(true, false, true, true, false)]
    public void Xray_ShouldAnswerWithIPv4Only(bool tun, bool tunnelIPv6, bool networkIPv6, bool serverIPv6Only, bool hidden)
    {
        var cfg = JsonUtils.Deserialize<V2rayConfig>(
            Generate(ECoreType.Xray, tun, tunnelIPv6, networkIPv6, serverIPv6Only))!;

        var dns = JsonUtils.SerializeToNode(cfg.dns)!;
        (dns["queryStrategy"]?.GetValue<string>() == "UseIPv4").Should().Be(hidden);
        if (tun && networkIPv6)
        {
            // Still in the tunnel: hiding the addresses must not open a way past the VPN.
            cfg.inbounds.First(i => i.protocol == "tun").settings.autoSystemRoutingTable.Should().Contain("::/0");
        }
    }

    [Test]
    [Arguments(true, false, true, false, true)]
    [Arguments(false, false, true, false, false)]
    [Arguments(true, true, true, false, false)]
    [Arguments(true, false, false, false, false)]
    public void Singbox_ShouldAnswerWithIPv4Only(bool tun, bool tunnelIPv6, bool networkIPv6, bool serverIPv6Only, bool hidden)
    {
        var cfg = JsonUtils.Deserialize<SingboxConfig>(
            Generate(ECoreType.sing_box, tun, tunnelIPv6, networkIPv6, serverIPv6Only))!;

        cfg.dns!.rules!.Any(r => r.action == "predefined" && r.query_type?.SequenceEqual([28]) == true)
            .Should().Be(hidden);
    }

    [Test]
    [Arguments("UseIPv6", false)]
    [Arguments("UseIPv6v4", true)]
    [Arguments("AsIs", true)]
    [Arguments(null, true)]
    public void HideAddresses_ShouldRespectAnIPv6OnlyStrategy(string? strategy, bool hidden)
    {
        foreach (var set in new Action<SimpleDNSItem>[]
                 {
                     d => d.Strategy4Freedom = strategy,
                     d => d.Strategy4Proxy = strategy,
                     d => d.Strategy4ProxyDial = strategy,
                 })
        {
            var config = CoreConfigTestFactory.CreateConfigWithTun(ECoreType.Xray, false);
            set(config.SimpleDNSItem);
            var context = CoreConfigTestFactory.CreateContext(config,
                CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray), ECoreType.Xray);

            SvoRayTunIPv6.HideAddresses(context).Should().Be(hidden);
        }
    }

    [Test]
    public void IsIPv6Only_ShouldNeedKnownAddresses()
    {
        var v4 = IPAddress.Parse("198.51.100.1");
        var v6 = IPAddress.Parse("2001:db8::1");

        SvoRayTunIPv6.IsIPv6Only([]).Should().BeFalse();
        SvoRayTunIPv6.IsIPv6Only([v4]).Should().BeFalse();
        SvoRayTunIPv6.IsIPv6Only([v4, v6]).Should().BeFalse();
        SvoRayTunIPv6.IsIPv6Only([v6]).Should().BeTrue();
    }

    private static string Generate(ECoreType core, bool tun, bool tunnelIPv6, bool networkIPv6, bool serverIPv6Only)
    {
        var config = CoreConfigTestFactory.CreateConfigWithTun(core, tunnelIPv6);
        config.TunModeItem.EnableTun = tun;
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var context = CoreConfigTestFactory.CreateContext(config,
            CoreConfigTestFactory.CreateVmessNode(core), core, networkIPv6) with
        {
            IsServerIPv6Only = serverIPv6Only,
        };

        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue(result.Msg);
        return result.Data!.ToString()!;
    }
}
