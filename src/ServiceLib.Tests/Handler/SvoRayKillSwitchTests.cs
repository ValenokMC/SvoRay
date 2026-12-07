using ServiceLib.Handler;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

// The fakes read fields the tests set; TUnit creates a new instance for every test, as xUnit did.
#pragma warning disable TUnit0018

/// <summary>
/// The kill switch's filter plan, and how it is put up and kept current, with the firewall and
/// the adapters faked. What WFP itself makes of the filters is checked on Windows in
/// <see cref="SvoRayWfpWindowsTests"/>.
/// </summary>
[NotInParallel("SvoRayKillSwitch")]
public class SvoRayKillSwitchTests : IDisposable
{
    private const string Core = @"C:\Program Files\SvoRay\bin\xray\xray.exe";
    private const string App = @"C:\Program Files\SvoRay\SvoRay.exe";

    private readonly Func<IKillSwitchFirewall> _create = SvoRayKillSwitch.CreateFirewall;
    private readonly Func<string, ulong?> _find = SvoRayKillSwitch.FindInterfaceLuid;
    private readonly Func<IReadOnlyList<string>> _apps = SvoRayKillSwitch.FindTrustedApps;
    private readonly Func<IReadOnlyList<(IPAddress Address, byte Prefix)>> _servers = SvoRayKillSwitch.FindServerNetworks;
    private readonly Func<IReadOnlyDictionary<IPAddress, IReadOnlyList<KillSwitchPort>>> _ports = SvoRayKillSwitch.FindServerPorts;
    private readonly Func<bool> _ssh = SvoRayKillSwitch.ServerSsh;
    private readonly List<(IPAddress Address, byte Prefix)> _serverNetworks = [];
    private readonly Dictionary<IPAddress, IReadOnlyList<KillSwitchPort>> _serverPorts = [];
    private readonly List<FakeFirewall> _firewalls = [];
    private readonly Dictionary<string, ulong> _adapters = [];
    private bool _refuse;
    private bool _serverSsh;

    public SvoRayKillSwitchTests()
    {
        SvoRayKillSwitch.Disengage();
        SvoRayKillSwitch.CreateFirewall = () =>
        {
            var firewall = new FakeFirewall(this);
            _firewalls.Add(firewall);
            return firewall;
        };
        SvoRayKillSwitch.FindInterfaceLuid = name => _adapters.TryGetValue(name, out var luid) ? luid : null;
        SvoRayKillSwitch.FindTrustedApps = () => [App, Core];
        SvoRayKillSwitch.FindServerNetworks = () => _serverNetworks.ToList();
        SvoRayKillSwitch.FindServerPorts = () => new Dictionary<IPAddress, IReadOnlyList<KillSwitchPort>>(_serverPorts);
        SvoRayKillSwitch.ServerSsh = () => _serverSsh;
    }

    public void Dispose()
    {
        SvoRayKillSwitch.Disengage();
        SvoRayKillSwitch.CreateFirewall = _create;
        SvoRayKillSwitch.FindInterfaceLuid = _find;
        SvoRayKillSwitch.FindTrustedApps = _apps;
        SvoRayKillSwitch.FindServerNetworks = _servers;
        SvoRayKillSwitch.FindServerPorts = _ports;
        SvoRayKillSwitch.ServerSsh = _ssh;
    }

    [Test]
    public void Plan_ShouldLetAnyProgramReachTheVpnServer()
    {
        // TUN keeps the server's address out of the tunnel. A program that connects to it -
        // a provider can answer a blocked service's name with the server's address - goes out
        // directly, and the kill switch must not cut it off.
        var server4 = IPAddress.Parse("45.0.2.10");
        var server6 = IPAddress.Parse("2001:db8::10");
        var plan = SvoRayKillSwitch.Plan([Core], [42], [(server4, 32), (server6, 128)]);

        foreach (var layer in Enum.GetValues<KillSwitchLayer>())
        {
            var v6 = layer is KillSwitchLayer.ConnectV6 or KillSwitchLayer.AcceptV6;
            var server = v6
                ? new KillSwitchCondition.RemoteNetwork(server6, 128)
                : new KillSwitchCondition.RemoteNetwork(server4, 32);
            plan.Should().ContainSingle(f => f.Layer == layer && f.Name == "VPN server")
                .Which.Should().Match<KillSwitchFilter>(f =>
                    f.Permit && f.Weight == SvoRayKillSwitch.PermitWeight
                    && f.Conditions.Count == 1 && f.Conditions[0] == server);
        }
    }

    [Test]
    [Arguments("45.0.2.10/32", "45.0.2.10", 32)]
    [Arguments("45.0.2.10", "45.0.2.10", 32)]
    [Arguments(" 2001:db8::10/128 ", "2001:db8::10", 128)]
    public void ParseServerNetworks_ShouldTakeSingleHosts(string route, string address, byte prefix)
    {
        SvoRayKillSwitch.ParseServerNetworks([route])
            .Should().Equal((IPAddress.Parse(address), prefix));
    }

    [Test]
    [Arguments("10.0.0.0/8")]
    [Arguments("0.0.0.0/0")]
    [Arguments("2001:db8::/32")]
    [Arguments("vpn.example.com")]
    [Arguments("45.0.2.10/abc")]
    public void ParseServerNetworks_ShouldNotOpenWholeRanges(string route)
    {
        // A range typed into the advanced settings is not the server; opening it would be a hole.
        SvoRayKillSwitch.ParseServerNetworks([route]).Should().BeEmpty();
    }

    [Test]
    public void Engage_ShouldApplyAgainWhenTheServerChanges()
    {
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _serverNetworks.Add((IPAddress.Parse("45.0.2.10"), 32));
        SvoRayKillSwitch.Engage().Should().BeTrue();

        var applied = _firewalls.Single().Applied;
        applied.Should().HaveCount(2);
        applied[1].Should().Contain(f => f.Name == "VPN server");
    }

    [Test]
    public void Engage_ShouldNarrowTheServerToItsPortsOnceTheyAreKnown()
    {
        var server = IPAddress.Parse("203.0.113.10");
        _serverNetworks.Add((server, 32));
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _serverPorts[server] = [new KillSwitchPort(KillSwitchPort.Tcp, 8443)];
        SvoRayKillSwitch.Engage().Should().BeTrue();
        SvoRayKillSwitch.Engage().Should().BeTrue();

        var applied = _firewalls.Single().Applied;
        applied.Should().HaveCount(2, "known ports change the plan once");
        applied[0].Where(f => f is { Name: "VPN server", Layer: KillSwitchLayer.ConnectV4 })
            .Should().ContainSingle().Which.Conditions.Should().Equal(new KillSwitchCondition.RemoteNetwork(server, 32));
        applied[1].Where(f => f is { Name: "VPN server", Layer: KillSwitchLayer.ConnectV4 })
            .Select(f => f.Conditions.OfType<KillSwitchCondition.RemotePort>().Single().Port)
            .Should().BeEquivalentTo(new ushort[] { 80, 443, 443, 8443 });
    }

    [Test]
    public void Engage_ShouldAddSshToTheServerOnlyWhileTheUserAllowsIt()
    {
        var server = IPAddress.Parse("203.0.113.10");
        _serverNetworks.Add((server, 32));
        _serverPorts[server] = [new KillSwitchPort(KillSwitchPort.Udp, 51849)];

        SvoRayKillSwitch.Engage().Should().BeTrue();
        _serverSsh = true;
        SvoRayKillSwitch.Engage().Should().BeTrue();
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _serverSsh = false;
        SvoRayKillSwitch.Engage().Should().BeTrue();

        var applied = _firewalls.Single().Applied;
        applied.Should().HaveCount(3, "the setting changes the plan each time it is switched, and only then");
        static IEnumerable<string> Server(IReadOnlyList<KillSwitchFilter> plan) => plan
            .Where(f => f is { Name: "VPN server", Layer: KillSwitchLayer.ConnectV4 })
            .Select(f => $"{f.Conditions.OfType<KillSwitchCondition.Protocol>().Single().Number}/{f.Conditions.OfType<KillSwitchCondition.RemotePort>().Single().Port}");
        Server(applied[0]).Should().BeEquivalentTo("6/80", "6/443", "17/443", "17/51849");
        Server(applied[1]).Should().BeEquivalentTo("6/22", "6/80", "6/443", "17/443", "17/51849");
        Server(applied[2]).Should().BeEquivalentTo("6/80", "6/443", "17/443", "17/51849");
    }

    [Test]
    public void WithSsh_ShouldAddSshOnceAndOnlyWhenAsked()
    {
        var known = IPAddress.Parse("203.0.113.10");
        var ports = new Dictionary<IPAddress, IReadOnlyList<KillSwitchPort>>
        {
            [known] = [new KillSwitchPort(KillSwitchPort.Tcp, 22), new KillSwitchPort(KillSwitchPort.Tcp, 8443)],
        };

        SvoRayKillSwitch.WithSsh(ports, false).Should().BeSameAs(ports);
        var withSsh = SvoRayKillSwitch.WithSsh(ports, true);
        withSsh.Keys.Should().Equal(known);
        withSsh[known].Should().Equal(new KillSwitchPort(KillSwitchPort.Tcp, 22), new KillSwitchPort(KillSwitchPort.Tcp, 8443));
    }

    [Test]
    public void Plan_ShouldEndEveryLayerWithAHardBlockOfEverything()
    {
        var plan = SvoRayKillSwitch.Plan([Core], [42]);

        foreach (var layer in Enum.GetValues<KillSwitchLayer>())
        {
            plan.Should().ContainSingle(f => f.Layer == layer && !f.Permit && f.Conditions.Count == 0)
                .Which.Weight.Should().Be(SvoRayKillSwitch.BlockWeight);
            plan.Where(f => f.Layer == layer).Max(f => f.Weight).Should().Be(SvoRayKillSwitch.PermitWeight);
        }
    }

    [Test]
    public void Plan_ShouldLetTheTunnelTheCoresAndLoopbackThroughOnEveryLayer()
    {
        var plan = SvoRayKillSwitch.Plan([App, Core], [42, 43]);

        foreach (var layer in Enum.GetValues<KillSwitchLayer>())
        {
            var permits = plan.Where(f => f.Layer == layer && f.Permit && f.Weight == SvoRayKillSwitch.PermitWeight)
                .Where(f => f.Conditions.Count == 1)
                .Select(f => f.Conditions[0])
                .ToList();
            permits.Should().Contain(new KillSwitchCondition.Loopback());
            permits.Should().Contain(new KillSwitchCondition.Interface(42));
            permits.Should().Contain(new KillSwitchCondition.Interface(43));
            permits.Should().Contain(new KillSwitchCondition.Application(App));
            permits.Should().Contain(new KillSwitchCondition.Application(Core));
        }
    }

    [Test]
    public void Plan_WithoutATunnel_ShouldStillBlock()
    {
        var plan = SvoRayKillSwitch.Plan([Core], []);

        plan.Should().NotContain(f => f.Conditions.Any(c => c is KillSwitchCondition.Interface));
        plan.Count(f => !f.Permit && f.Conditions.Count == 0).Should().Be(4);
    }

    [Test]
    public void Plan_ShouldBlockDnsOutsideTheVpnAboveTheLocalNetwork()
    {
        var plan = SvoRayKillSwitch.Plan([Core], [42]);

        var dns = plan.Where(f => f.Name.StartsWith("DNS", StringComparison.Ordinal)).ToList();
        dns.Should().HaveCount(4);
        dns.Should().OnlyContain(f => !f.Permit
            && f.Weight > SvoRayKillSwitch.LanWeight
            && f.Weight < SvoRayKillSwitch.PermitWeight
            && (f.Layer == KillSwitchLayer.ConnectV4 || f.Layer == KillSwitchLayer.ConnectV6)
            && f.Conditions.Contains(new KillSwitchCondition.RemotePort(53)));
        var protocols = dns.Select(f => f.Conditions.OfType<KillSwitchCondition.Protocol>().Single().Number).ToList();
        protocols.Count(p => p == 6).Should().Be(2, "TCP on both connect layers");
        protocols.Count(p => p == 17).Should().Be(2, "UDP on both connect layers");
    }

    [Test]
    public void Plan_ShouldOnlyOpenPrivateRangesForTheLocalNetwork()
    {
        var plan = SvoRayKillSwitch.Plan([Core], [42]);

        var lan = plan.Where(f => f.Weight == SvoRayKillSwitch.LanWeight).ToList();
        lan.Should().OnlyContain(f => f.Permit);
        var networks = lan.Select(f => (KillSwitchCondition.RemoteNetwork)f.Conditions.Single()).ToList();

        foreach (var network in networks)
        {
            var v6Layer = lan.First(f => f.Conditions.Single() == network).Layer
                is KillSwitchLayer.ConnectV6 or KillSwitchLayer.AcceptV6;
            (network.Address.AddressFamily == AddressFamily.InterNetworkV6).Should().Be(v6Layer);
        }

        string[] publicAddresses = ["1.1.1.1", "8.8.8.8", "77.88.8.8", "100.63.255.255", "100.128.0.0", "192.0.1.1", "2606:4700:4700::1111"];
        foreach (var address in publicAddresses.Select(IPAddress.Parse))
        {
            networks.Should().NotContain(n => Contains(n, address), $"{address} is on the internet");
        }

        string[] localAddresses = ["192.168.1.1", "10.0.0.138", "172.20.1.2", "169.254.10.1", "239.255.255.250", "fe80::1", "fd00::1",
            "100.64.0.1", "100.100.100.100", "100.127.255.254", "192.0.0.2", "192.0.0.170"];
        foreach (var address in localAddresses.Select(IPAddress.Parse))
        {
            networks.Should().Contain(n => Contains(n, address), $"{address} is on the local network");
        }
    }

    [Test]
    public void Plan_ShouldKeepTheAddressLease()
    {
        var plan = SvoRayKillSwitch.Plan([], []);

        // The client's ports on every layer, as before; the addresses are narrowed per layer
        // (see SvoRayKillSwitchAllowanceTests).
        var dhcp = plan.Where(f => f.Name == "DHCP").ToList();
        dhcp.Should().OnlyContain(f => f.Permit);
        foreach (var layer in Enum.GetValues<KillSwitchLayer>())
        {
            var v6 = layer is KillSwitchLayer.ConnectV6 or KillSwitchLayer.AcceptV6;
            dhcp.Where(f => f.Layer == layer).Should().NotBeEmpty().And.OnlyContain(f =>
                f.Conditions.Contains(new KillSwitchCondition.Protocol(17))
                && f.Conditions.Contains(new KillSwitchCondition.LocalPort((ushort)(v6 ? 546 : 68)))
                && f.Conditions.Contains(new KillSwitchCondition.RemotePort((ushort)(v6 ? 547 : 67))));
        }
        dhcp.Single(f => f.Layer == KillSwitchLayer.AcceptV4).Conditions.Should().HaveCount(3);
        dhcp.Where(f => f.Layer == KillSwitchLayer.ConnectV4).Should()
            .Contain(f => f.Conditions.Contains(new KillSwitchCondition.RemoteNetwork(IPAddress.Broadcast, 32)));
    }

    [Test]
    public void Engage_ShouldApplyOnceAndAgainOnlyWhenTheTunnelChanges()
    {
        SvoRayKillSwitch.Engage().Should().BeTrue();
        SvoRayKillSwitch.IsEngaged.Should().BeTrue();
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _firewalls.Should().ContainSingle().Which.Applied.Should().HaveCount(1);

        _adapters["singbox_tun"] = 77;
        SvoRayKillSwitch.Engage().Should().BeTrue();

        var firewall = _firewalls.Single();
        firewall.Applied.Should().HaveCount(2);
        firewall.Applied[0].Should().NotContain(f => f.Conditions.Contains(new KillSwitchCondition.Interface(77)));
        firewall.Applied[1].Should().Contain(f => f.Conditions.Contains(new KillSwitchCondition.Interface(77)));
    }

    [Test]
    public void Engage_WhenWindowsRefuses_ShouldReportItAndHoldNothing()
    {
        _refuse = true;

        SvoRayKillSwitch.Engage().Should().BeFalse();

        SvoRayKillSwitch.IsEngaged.Should().BeFalse();
        _firewalls.Single().Disposed.Should().BeTrue();
    }

    [Test]
    public void Engage_WhenAnUpdateIsRefused_ShouldKeepTheFiltersInForce()
    {
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _refuse = true;
        _adapters["xray_tun"] = 5;

        SvoRayKillSwitch.Engage().Should().BeFalse();

        SvoRayKillSwitch.IsEngaged.Should().BeTrue();
        _firewalls.Single().Disposed.Should().BeFalse();

        // The next attempt tries the update again.
        _refuse = false;
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _firewalls.Single().Applied.Last().Should().Contain(f => f.Conditions.Contains(new KillSwitchCondition.Interface(5)));
    }

    [Test]
    public void Disengage_ShouldCloseTheFirewall()
    {
        SvoRayKillSwitch.Engage();

        SvoRayKillSwitch.Disengage();

        SvoRayKillSwitch.IsEngaged.Should().BeFalse();
        _firewalls.Single().Disposed.Should().BeTrue();
        SvoRayKillSwitch.Disengage();
    }

    [Test]
    [Arguments("192.168.0.0", 16, 0xC0A80000u, 0xFFFF0000u)]
    [Arguments("255.255.255.255", 32, 0xFFFFFFFFu, 0xFFFFFFFFu)]
    [Arguments("224.0.0.0", 4, 0xE0000000u, 0xF0000000u)]
    [Arguments("10.0.0.0", 8, 0x0A000000u, 0xFF000000u)]
    [Arguments("0.0.0.0", 0, 0u, 0u)]
    public void V4AddressAndMask_ShouldNotOverflowOnHighAddresses(string address, byte prefix, uint expectedAddress, uint expectedMask)
    {
        var (value, mask) = SvoRayWfp.V4AddressAndMask(IPAddress.Parse(address), prefix);

        value.Should().Be(expectedAddress);
        mask.Should().Be(expectedMask);
    }

    private static bool Contains(KillSwitchCondition.RemoteNetwork network, IPAddress address)
    {
        if (network.Address.AddressFamily != address.AddressFamily)
        {
            return false;
        }
        var a = network.Address.GetAddressBytes();
        var b = address.GetAddressBytes();
        for (var bit = 0; bit < network.PrefixLength; bit++)
        {
            var mask = 0x80 >> (bit % 8);
            if ((a[bit / 8] & mask) != (b[bit / 8] & mask))
            {
                return false;
            }
        }
        return true;
    }

    [Test]
    public void Engage_FiltersLost_ShouldPutThemBackInANewSession()
    {
        // A restart of the firewall service (BFE) deletes the dynamic filters; the plan is the same.
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _firewalls.Single().Intact = false;

        SvoRayKillSwitch.Engage().Should().BeTrue();

        _firewalls.Should().HaveCount(2);
        _firewalls[0].Disposed.Should().BeTrue("the dead session is closed");
        _firewalls[1].Applied.Should().ContainSingle();
        _firewalls[1].Applied[0].Should().BeEquivalentTo(_firewalls[0].Applied[0]);
        SvoRayKillSwitch.IsEngaged.Should().BeTrue();
    }

    [Test]
    public void Engage_FiltersIntact_ShouldNotTouchThem()
    {
        SvoRayKillSwitch.Engage().Should().BeTrue();
        SvoRayKillSwitch.Engage().Should().BeTrue();

        _firewalls.Should().ContainSingle().Which.Applied.Should().ContainSingle();
        _firewalls[0].Disposed.Should().BeFalse();
    }

    [Test]
    public void Engage_FiltersLostAndNotBackYet_ShouldRetry()
    {
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _firewalls.Single().Intact = false;
        _refuse = true;

        // The service is still starting: the new session cannot add the filters yet.
        SvoRayKillSwitch.Engage().Should().BeFalse();
        SvoRayKillSwitch.IsEngaged.Should().BeFalse();

        _refuse = false;
        SvoRayKillSwitch.Engage().Should().BeTrue();
        _firewalls.Last().Applied.Should().ContainSingle();
    }

    [Test]
    [Arguments(SvoRayWfp.Probe.Present, SvoRayWfp.Probe.Present, SvoRayWfp.Probe.Missing, false)]
    [Arguments(SvoRayWfp.Probe.Present, SvoRayWfp.Probe.Unknown, SvoRayWfp.Probe.Missing, false)]
    [Arguments(SvoRayWfp.Probe.Missing, SvoRayWfp.Probe.Unknown, SvoRayWfp.Probe.Present, true)]
    [Arguments(SvoRayWfp.Probe.Present, SvoRayWfp.Probe.Missing, SvoRayWfp.Probe.Present, true)]
    [Arguments(SvoRayWfp.Probe.Unknown, SvoRayWfp.Probe.Unknown, SvoRayWfp.Probe.Missing, true)]
    [Arguments(SvoRayWfp.Probe.Unknown, SvoRayWfp.Probe.Unknown, SvoRayWfp.Probe.Present, false)]
    [Arguments(SvoRayWfp.Probe.Unknown, SvoRayWfp.Probe.Unknown, SvoRayWfp.Probe.Unknown, false)]
    public void IsLost_ShouldTrustOnlyAPlainNotFound(SvoRayWfp.Probe ownSubLayer, SvoRayWfp.Probe ownFilter, SvoRayWfp.Probe fresh, bool lost)
    {
        // A dead handle alone proves nothing; a new session that finds no sublayer does.
        SvoRayWfp.IsLost(ownSubLayer, ownFilter, () => fresh).Should().Be(lost);
    }

    [Test]
    public void IsLost_OwnHandleAnswers_ShouldNotOpenANewSession()
    {
        Func<SvoRayWfp.Probe> fail = () => throw new InvalidOperationException("opened");

        SvoRayWfp.IsLost(SvoRayWfp.Probe.Present, SvoRayWfp.Probe.Present, fail).Should().BeFalse();
        SvoRayWfp.IsLost(SvoRayWfp.Probe.Missing, SvoRayWfp.Probe.Unknown, fail).Should().BeTrue();
    }
    private sealed class FakeFirewall(SvoRayKillSwitchTests owner) : IKillSwitchFirewall
    {
        public List<IReadOnlyList<KillSwitchFilter>> Applied { get; } = [];
        public bool Disposed { get; private set; }
        public bool Intact { get; set; } = true;

        public bool IsIntact() => Intact;

        public bool Apply(IReadOnlyList<KillSwitchFilter> filters)
        {
            if (owner._refuse)
            {
                return false;
            }
            Applied.Add(filters);
            return true;
        }

        public void Dispose() => Disposed = true;
    }
}
