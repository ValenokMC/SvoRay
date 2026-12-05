using ServiceLib.Tests.CoreConfig;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// One answer for the server's name, from the resolver chain to both places that use it: the
/// kill switch lets exactly those addresses through, and the core's DNS hosts send it there, in
/// TUN and in proxy mode. A poisoned system DNS answer reaches neither.
/// </summary>
[NotInParallel([CoreConfigTestFactory.AppManagerConfigKey, "SvoRayKillSwitch"])]
public class SvoRayServerAddressChainTests
{
    private const string Host = "example.com";
    private static readonly IPAddress Honest = IPAddress.Parse("203.0.113.7");
    private static readonly IPAddress Poisoned = IPAddress.Parse("198.51.100.66");
    private static readonly IPAddress Excluded = IPAddress.Parse("203.0.113.99");

    private sealed class FakeFirewall : IKillSwitchFirewall
    {
        public IReadOnlyList<KillSwitchFilter> Applied { get; private set; } = [];

        public bool Apply(IReadOnlyList<KillSwitchFilter> filters)
        {
            Applied = filters;
            return true;
        }

        public void Dispose()
        {
        }
    }

    private static Task<IReadOnlyList<IPAddress>> ResolveThroughTheChainAsync() =>
        SvoRayServerAddresses.ResolveAsync(
            Host,
            host => SvoRayDnsResolver.ResolveAsync(
                host,
                _ => Task.FromResult(new[] { Poisoned }),
                (url, _) => url.Contains("1.1.1.1", StringComparison.Ordinal)
                    ? throw new HttpRequestException("blocked")
                    : Task.FromResult(new[] { Honest })),
            preferKnown: false);

    private static List<string> CoreHosts(ECoreType core, bool tun)
    {
        var config = CoreConfigTestFactory.CreateConfig(core);
        config.TunModeItem.EnableTun = tun;
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = core == ECoreType.Xray
            ? CoreConfigTestFactory.CreateVmessNode(core)
            : CoreConfigTestFactory.CreateSocksNode(core);
        node.Address = Host;
        var context = CoreConfigTestFactory.CreateContext(config, node, core);
        context.ProtectDomainList.Add(Host);
        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue(result.Msg);
        var dns = JsonNode.Parse(result.Data!.ToString()!)!["dns"]!;
        var hosts = core == ECoreType.Xray
            ? dns["hosts"]![Host]
            : dns["servers"]!.AsArray().Single(s => s!["type"]?.ToString() == "hosts")!["predefined"]![Host];
        return hosts!.AsArray().Select(item => item!.GetValue<string>()).ToList();
    }

    [Test]
    public async Task ServerName_ShouldGiveTheKillSwitchAndTheCoreTheSameAnswer()
    {
        var create = SvoRayKillSwitch.CreateFirewall;
        var apps = SvoRayKillSwitch.FindTrustedApps;
        var luid = SvoRayKillSwitch.FindInterfaceLuid;
        var firewall = new FakeFirewall();
        try
        {
            SvoRayKillSwitch.Disengage();
            SvoRayServerAddresses.Reset();
            SvoRayKillSwitch.CreateFirewall = () => firewall;
            SvoRayKillSwitch.FindTrustedApps = () => [@"C:\Program Files\SvoRay\bin\xray\xray.exe"];
            SvoRayKillSwitch.FindInterfaceLuid = _ => null;

            (await ResolveThroughTheChainAsync()).Should().Equal(Honest);

            foreach (var core in new[] { ECoreType.Xray, ECoreType.sing_box })
            {
                foreach (var tun in new[] { false, true })
                {
                    CoreHosts(core, tun).Should().Equal([Honest.ToString()], $"{core}, TUN {tun}");
                }
            }

            // The kill switch reads the same addresses (and single hosts kept out of TUN) by itself.
            var config = CoreConfigTestFactory.CreateConfig();
            config.TunModeItem.RouteExcludeAddress = [$"{Excluded}/32", "10.0.0.0/8"];
            CoreConfigTestFactory.BindAppManagerConfig(config);
            SvoRayKillSwitch.Engage().Should().BeTrue();

            var servers = firewall.Applied
                .Where(f => f is { Name: "VPN server", Layer: KillSwitchLayer.ConnectV4, Permit: true })
                .Select(f => f.Conditions.Single())
                .OfType<KillSwitchCondition.RemoteNetwork>()
                .Select(n => $"{n.Address}/{n.PrefixLength}")
                .ToList();
            servers.Should().BeEquivalentTo([$"{Honest}/32", $"{Excluded}/32"]);
            firewall.Applied.SelectMany(f => f.Conditions).OfType<KillSwitchCondition.RemoteNetwork>()
                .Should().NotContain(n => n.Address.Equals(Poisoned));
            firewall.Applied.Where(f => f.Name == "VPN server")
                .Should().OnlyContain(f => f.Weight > SvoRayKillSwitch.DnsBlockWeight);
        }
        finally
        {
            SvoRayKillSwitch.Disengage();
            SvoRayKillSwitch.CreateFirewall = create;
            SvoRayKillSwitch.FindTrustedApps = apps;
            SvoRayKillSwitch.FindInterfaceLuid = luid;
            SvoRayServerAddresses.Reset();
        }
    }

    /// <summary>While the kill switch holds, a lookup that cannot get out keeps the last answer for both.</summary>
    [Test]
    public async Task KnownAnswer_ShouldStayWhenTheLookupFails()
    {
        try
        {
            SvoRayServerAddresses.Reset();
            await ResolveThroughTheChainAsync();

            var again = await SvoRayServerAddresses.ResolveAsync(
                Host,
                host => SvoRayDnsResolver.ResolveAsync(
                    host,
                    _ => throw new SocketException(),
                    (_, _) => throw new HttpRequestException("blocked")),
                preferKnown: false);

            again.Should().Equal(Honest);
            CoreHosts(ECoreType.Xray, true).Should().Equal(Honest.ToString());
        }
        finally
        {
            SvoRayServerAddresses.Reset();
        }
    }
}
