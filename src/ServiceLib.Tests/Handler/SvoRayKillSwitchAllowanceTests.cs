using ServiceLib.Handler;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The kill switch's allowances, read from the filter plan alone: the VPN server on its ports, DHCP
/// as client and as Mobile Hotspot server on the addresses it uses, and the local ranges. Pure
/// tests: no firewall, no adapters, no shared state.
/// </summary>
public class SvoRayKillSwitchAllowanceTests
{
    private const string Core = @"C:\Program Files\SvoRay\bin\xray\xray.exe";
    private const string App = @"C:\Program Files\SvoRay\SvoRay.exe";
    private static readonly IPAddress Server4 = IPAddress.Parse("203.0.113.10");
    private static readonly IPAddress Server6 = IPAddress.Parse("2001:db8::10");
    private static readonly IPAddress Other4 = IPAddress.Parse("203.0.113.20");

    private static readonly KillSwitchLayer[] Layers = Enum.GetValues<KillSwitchLayer>();

    private static bool IsV6(KillSwitchLayer layer) => layer is KillSwitchLayer.ConnectV6 or KillSwitchLayer.AcceptV6;

    private static bool IsOutgoing(KillSwitchLayer layer) => layer is KillSwitchLayer.ConnectV4 or KillSwitchLayer.ConnectV6;

    private static KillSwitchPort Tcp(ushort port) => new(KillSwitchPort.Tcp, port);

    private static KillSwitchPort Udp(ushort port) => new(KillSwitchPort.Udp, port);

    private static Dictionary<IPAddress, IReadOnlyList<KillSwitchPort>> Ports(IPAddress address, params KillSwitchPort[] ports) =>
        new() { [address] = ports };

    /// <summary>A plan with everything in it, and inputs a broken or hostile source could send.</summary>
    private static IEnumerable<IReadOnlyList<KillSwitchFilter>> Plans()
    {
        yield return SvoRayKillSwitch.Plan([], []);
        yield return SvoRayKillSwitch.Plan([App, Core], [42, 43], [(Server4, 32), (Server6, 128)], Ports(Server4, Tcp(443)));
        yield return SvoRayKillSwitch.Plan(
            [Core],
            [42],
            [
                (IPAddress.Any, 0), (IPAddress.IPv6Any, 0), (IPAddress.Any, 32), (IPAddress.IPv6Any, 128),
                (IPAddress.Broadcast, 32), (IPAddress.Parse("203.0.113.0"), 24), (IPAddress.Parse("2001:db8::"), 32),
                (Server4, 32),
            ],
            new Dictionary<IPAddress, IReadOnlyList<KillSwitchPort>>
            {
                [IPAddress.Any] = [Tcp(0)],
                [Server4] = [new KillSwitchPort(1, 443)],
            });
    }

    [Test]
    public void Plan_ShouldNeverAllowEverything()
    {
        foreach (var plan in Plans())
        {
            plan.Where(f => f.Permit).Should().OnlyContain(f => f.Conditions.Count > 0, "a permit without conditions lets everything through");
            plan.Where(f => f.Permit).SelectMany(f => f.Conditions).OfType<KillSwitchCondition.RemoteNetwork>()
                .Should().OnlyContain(n => n.PrefixLength >= 4, "no permit opens a quarter of the internet or more");
            plan.Where(f => f.Permit)
                .Where(f => f.Conditions.All(c => c is KillSwitchCondition.Protocol or KillSwitchCondition.RemotePort))
                .Should().BeEmpty("a protocol or port alone is no limit");
        }
    }

    [Test]
    public void Plan_ShouldAllowTheServerAsSingleHostsOnly()
    {
        foreach (var plan in Plans())
        {
            var servers = plan.Where(f => f.Name == "VPN server").ToList();
            servers.Should().OnlyContain(f => f.Permit);
            foreach (var filter in servers)
            {
                var network = filter.Conditions.OfType<KillSwitchCondition.RemoteNetwork>().Should().ContainSingle().Subject;
                network.PrefixLength.Should().Be((byte)(IsV6(filter.Layer) ? 128 : 32));
                (network.Address.AddressFamily == AddressFamily.InterNetworkV6).Should().Be(IsV6(filter.Layer));
                network.Address.Should().NotBe(IPAddress.Any).And.NotBe(IPAddress.IPv6Any).And.NotBe(IPAddress.Broadcast);
            }
        }
    }

    [Test]
    public void Plan_ShouldKeepTheWeightsInRangeAndInOrder()
    {
        SvoRayKillSwitch.PermitWeight.Should().BeLessThanOrEqualTo(15, "WFP takes 0 to 15 as a byte weight");
        SvoRayKillSwitch.PermitWeight.Should().BeGreaterThan(SvoRayKillSwitch.DnsBlockWeight);
        SvoRayKillSwitch.DnsBlockWeight.Should().BeGreaterThan(SvoRayKillSwitch.LanWeight);
        SvoRayKillSwitch.LanWeight.Should().BeGreaterThan(SvoRayKillSwitch.BlockWeight);

        foreach (var plan in Plans())
        {
            foreach (var filter in plan)
            {
                var expected = filter.Name switch
                {
                    "Local network" => SvoRayKillSwitch.LanWeight,
                    "DNS outside the VPN" => SvoRayKillSwitch.DnsBlockWeight,
                    "Everything else" => SvoRayKillSwitch.BlockWeight,
                    _ => SvoRayKillSwitch.PermitWeight,
                };
                filter.Weight.Should().Be(expected, filter.Name);
                filter.Permit.Should().Be(filter.Weight is SvoRayKillSwitch.PermitWeight or SvoRayKillSwitch.LanWeight, filter.Name);
            }
        }
    }

    [Test]
    public void Plan_ShouldAllowAKnownServerOnItsOwnAndWebPortsOnly()
    {
        var plan = SvoRayKillSwitch.Plan([Core], [], [(Server4, 32), (Server6, 128)],
            new Dictionary<IPAddress, IReadOnlyList<KillSwitchPort>>
            {
                [Server4] = [Tcp(8443)],
                [Server6] = [Udp(443), Tcp(443)],
            });

        foreach (var layer in Layers)
        {
            var server = IsV6(layer) ? new KillSwitchCondition.RemoteNetwork(Server6, 128) : new KillSwitchCondition.RemoteNetwork(Server4, 32);
            KillSwitchPort[] expected = IsV6(layer)
                ? [Tcp(80), Tcp(443), Udp(443)]
                : [Tcp(80), Tcp(443), Tcp(8443), Udp(443)];
            var filters = plan.Where(f => f.Layer == layer && f.Name == "VPN server").ToList();
            filters.Should().OnlyContain(f => f.Conditions.Count == 3 && f.Conditions[0] == server);
            filters.Select(f => new KillSwitchPort(
                    f.Conditions.OfType<KillSwitchCondition.Protocol>().Single().Number,
                    f.Conditions.OfType<KillSwitchCondition.RemotePort>().Single().Port))
                .Should().Equal(expected);
        }
    }

    [Test]
    public void Plan_ShouldKeepEveryPortForAServerWhosePortsAreUnknown()
    {
        KillSwitchPort[] tooMany = Enumerable.Range(1, SvoRayKillSwitch.MaxServerPorts + 1).Select(p => Tcp((ushort)(10000 + p))).ToArray();
        Dictionary<IPAddress, IReadOnlyList<KillSwitchPort>>?[] unknown =
        [
            null,
            [],
            Ports(Other4, Tcp(443)),
            Ports(Server4),
            Ports(Server4, Tcp(0)),
            Ports(Server4, new KillSwitchPort(1, 443)),
            Ports(Server4, tooMany),
        ];

        foreach (var ports in unknown)
        {
            var plan = SvoRayKillSwitch.Plan([Core], [], [(Server4, 32)], ports);

            plan.Where(f => f.Name == "VPN server").Should().HaveCount(2)
                .And.OnlyContain(f => f.Conditions.Count == 1
                    && f.Conditions[0] == new KillSwitchCondition.RemoteNetwork(Server4, 32));
        }
    }

    [Test]
    public void Plan_ShouldNameTheAddressesOfEveryDhcpAllowanceButTheAnswerToThePc()
    {
        var plan = SvoRayKillSwitch.Plan([], []);

        var dhcp = plan.Where(f => f.Name.StartsWith("DHCP", StringComparison.Ordinal)).ToList();
        dhcp.Should().OnlyContain(f => f.Permit && f.Weight == SvoRayKillSwitch.PermitWeight);
        foreach (var filter in dhcp)
        {
            if (filter is { Name: "DHCP", Layer: KillSwitchLayer.AcceptV4 })
            {
                // The answer to the PC's own request comes from the DHCP server or the ISP's relay,
                // whose address can be public and is not known before the PC has one.
                filter.Conditions.Should().Equal(
                    new KillSwitchCondition.Protocol(17),
                    new KillSwitchCondition.LocalPort(68),
                    new KillSwitchCondition.RemotePort(67));
                continue;
            }
            filter.Conditions.OfType<KillSwitchCondition.RemoteNetwork>().Should().ContainSingle($"{filter.Name} on {filter.Layer}");
        }

        string[] internet = ["1.1.1.1", "8.8.8.8", "77.88.8.8", "203.0.113.10", "2606:4700:4700::1111", "2001:db8::10"];
        var networks = dhcp.SelectMany(f => f.Conditions).OfType<KillSwitchCondition.RemoteNetwork>().ToList();
        foreach (var address in internet.Select(IPAddress.Parse))
        {
            networks.Should().NotContain(n => Contains(n, address), $"{address} is not where DHCP talks");
        }
    }

    [Test]
    public void Plan_ShouldLetDhcpReachTheAddressesItUses()
    {
        var plan = SvoRayKillSwitch.Plan([], []);

        List<KillSwitchCondition.RemoteNetwork> Remotes(string name, KillSwitchLayer layer) => plan
            .Where(f => f.Name == name && f.Layer == layer)
            .SelectMany(f => f.Conditions).OfType<KillSwitchCondition.RemoteNetwork>().ToList();

        // Client: the broadcast and the server that gave the lease; DHCPv6 on the link.
        Remotes("DHCP", KillSwitchLayer.ConnectV4).Should().Contain(n => Contains(n, IPAddress.Broadcast))
            .And.Contain(n => Contains(n, IPAddress.Parse("192.168.1.1")))
            .And.Contain(n => Contains(n, IPAddress.Parse("100.64.0.1")));
        Remotes("DHCP", KillSwitchLayer.ConnectV6).Should().Contain(new KillSwitchCondition.RemoteNetwork(IPAddress.Parse("ff02::1:2"), 128))
            .And.Contain(n => Contains(n, IPAddress.Parse("fe80::1")));
        Remotes("DHCP", KillSwitchLayer.AcceptV6).Should().ContainSingle().Which.Should()
            .Be(new KillSwitchCondition.RemoteNetwork(IPAddress.Parse("fe80::"), 10));

        // Server (Mobile Hotspot): asked from 0.0.0.0 or the address it gave, answers by broadcast
        // or to that address.
        Remotes("DHCP server", KillSwitchLayer.AcceptV4).Should().Contain(new KillSwitchCondition.RemoteNetwork(IPAddress.Any, 32))
            .And.Contain(n => Contains(n, IPAddress.Parse("192.168.137.2")));
        Remotes("DHCP server", KillSwitchLayer.ConnectV4).Should().Contain(n => Contains(n, IPAddress.Broadcast))
            .And.Contain(n => Contains(n, IPAddress.Parse("192.168.137.2")))
            .And.NotContain(n => Contains(n, IPAddress.Any));
        Remotes("DHCP server", KillSwitchLayer.ConnectV6).Should().ContainSingle(n => Contains(n, IPAddress.Parse("fe80::2")));
        Remotes("DHCP server", KillSwitchLayer.AcceptV6).Should().ContainSingle(n => Contains(n, IPAddress.Parse("fe80::2")));
    }

    [Test]
    public void Plan_ShouldServeAddressesAsMobileHotspotOnEveryLayer()
    {
        var plan = SvoRayKillSwitch.Plan([], []);

        foreach (var layer in Layers)
        {
            var v6 = IsV6(layer);
            plan.Where(f => f.Layer == layer && f.Name == "DHCP server").Should().NotBeEmpty()
                .And.OnlyContain(f => f.Permit
                    && f.Conditions.Contains(new KillSwitchCondition.Protocol(17))
                    && f.Conditions.Contains(new KillSwitchCondition.LocalPort((ushort)(v6 ? 547 : 67)))
                    && f.Conditions.Contains(new KillSwitchCondition.RemotePort((ushort)(v6 ? 546 : 68))));
        }
    }

    [Test]
    [Arguments("100.64.0.0", 10)]
    [Arguments("192.0.0.0", 24)]
    public void Plan_ShouldTreatTheRangeAsLocal(string address, byte prefix)
    {
        var plan = SvoRayKillSwitch.Plan([], []);
        var network = new KillSwitchCondition.RemoteNetwork(IPAddress.Parse(address), prefix);

        foreach (var layer in Layers.Where(l => !IsV6(l)))
        {
            plan.Should().ContainSingle(f => f.Layer == layer && f.Name == "Local network" && f.Conditions.Single() == network)
                .Which.Should().Match<KillSwitchFilter>(f => f.Permit && f.Weight == SvoRayKillSwitch.LanWeight);
        }
    }

    [Test]
    public void Plan_ShouldStayBoundedForManyServers()
    {
        var servers = Enumerable.Range(0, 1000)
            .SelectMany(i => new[]
            {
                (new IPAddress([198, 18, (byte)(i / 256), (byte)(i % 256)]), (byte)32),
                (IPAddress.Parse($"2001:db8::{i:x}"), (byte)128),
            })
            .ToList();
        var ports = servers.ToDictionary(s => s.Item1, IReadOnlyList<KillSwitchPort> (_) => [Tcp(8443), Udp(8443)]);

        var plan = SvoRayKillSwitch.Plan([Core], [42], servers, ports);

        var serverFilters = plan.Where(f => f.Name == "VPN server").ToList();
        serverFilters.SelectMany(f => f.Conditions).OfType<KillSwitchCondition.RemoteNetwork>()
            .Select(n => n.Address).Distinct().Should().HaveCount(SvoRayKillSwitch.MaxServerAddresses);
        // Each address on two layers, with its two ports and the three web ports.
        serverFilters.Should().HaveCount(SvoRayKillSwitch.MaxServerAddresses * 2 * 5);
        plan.Count.Should().BeLessThan(SvoRayKillSwitch.Plan([Core], [42]).Count + serverFilters.Count + 1);
    }

    [Test]
    public void Plan_ShouldMatchTheSnapshot()
    {
        var plan = SvoRayKillSwitch.Plan(
            [App, Core],
            [42],
            [(Server4, 32), (Server6, 128), (Other4, 32)],
            Ports(Server4, Tcp(8443)));

        // A representative plan in full: a change to any allowance shows up here line by line.
        var lines = plan.Select(f => $"{f.Layer} {(f.Permit ? "permit" : "block")} {f.Weight} {f.Name}"
            + (f.Conditions.Count == 0 ? "" : ": " + string.Join(", ", f.Conditions.Select(Describe))));

        lines.Should().Equal(Snapshot.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private const string Snapshot = """
        ConnectV4 permit 15 Loopback: loopback
        ConnectV4 permit 15 VPN tunnel: interface 42
        ConnectV4 permit 15 VPN program: app SvoRay.exe
        ConnectV4 permit 15 VPN program: app xray.exe
        ConnectV4 permit 15 VPN server: remote 203.0.113.10/32, proto 6, remote port 80
        ConnectV4 permit 15 VPN server: remote 203.0.113.10/32, proto 6, remote port 443
        ConnectV4 permit 15 VPN server: remote 203.0.113.10/32, proto 6, remote port 8443
        ConnectV4 permit 15 VPN server: remote 203.0.113.10/32, proto 17, remote port 443
        ConnectV4 permit 15 VPN server: remote 203.0.113.20/32
        ConnectV4 permit 15 DHCP: proto 17, local port 68, remote port 67, remote 255.255.255.255/32
        ConnectV4 permit 15 DHCP: proto 17, local port 68, remote port 67, remote 10.0.0.0/8
        ConnectV4 permit 15 DHCP: proto 17, local port 68, remote port 67, remote 172.16.0.0/12
        ConnectV4 permit 15 DHCP: proto 17, local port 68, remote port 67, remote 192.168.0.0/16
        ConnectV4 permit 15 DHCP: proto 17, local port 68, remote port 67, remote 100.64.0.0/10
        ConnectV4 permit 15 DHCP: proto 17, local port 68, remote port 67, remote 192.0.0.0/24
        ConnectV4 permit 15 DHCP: proto 17, local port 68, remote port 67, remote 169.254.0.0/16
        ConnectV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 255.255.255.255/32
        ConnectV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 10.0.0.0/8
        ConnectV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 172.16.0.0/12
        ConnectV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 192.168.0.0/16
        ConnectV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 100.64.0.0/10
        ConnectV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 192.0.0.0/24
        ConnectV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 169.254.0.0/16
        ConnectV4 block 13 DNS outside the VPN: proto 17, remote port 53
        ConnectV4 block 13 DNS outside the VPN: proto 6, remote port 53
        ConnectV4 permit 12 Local network: remote 10.0.0.0/8
        ConnectV4 permit 12 Local network: remote 172.16.0.0/12
        ConnectV4 permit 12 Local network: remote 192.168.0.0/16
        ConnectV4 permit 12 Local network: remote 100.64.0.0/10
        ConnectV4 permit 12 Local network: remote 192.0.0.0/24
        ConnectV4 permit 12 Local network: remote 169.254.0.0/16
        ConnectV4 permit 12 Local network: remote 224.0.0.0/4
        ConnectV4 permit 12 Local network: remote 255.255.255.255/32
        ConnectV4 block 0 Everything else
        ConnectV6 permit 15 Loopback: loopback
        ConnectV6 permit 15 VPN tunnel: interface 42
        ConnectV6 permit 15 VPN program: app SvoRay.exe
        ConnectV6 permit 15 VPN program: app xray.exe
        ConnectV6 permit 15 VPN server: remote 2001:db8::10/128
        ConnectV6 permit 15 DHCP: proto 17, local port 546, remote port 547, remote ff02::1:2/128
        ConnectV6 permit 15 DHCP: proto 17, local port 546, remote port 547, remote fe80::/10
        ConnectV6 permit 15 DHCP server: proto 17, local port 547, remote port 546, remote fe80::/10
        ConnectV6 block 13 DNS outside the VPN: proto 17, remote port 53
        ConnectV6 block 13 DNS outside the VPN: proto 6, remote port 53
        ConnectV6 permit 12 Local network: remote fe80::/10
        ConnectV6 permit 12 Local network: remote fc00::/7
        ConnectV6 permit 12 Local network: remote ff00::/8
        ConnectV6 block 0 Everything else
        AcceptV4 permit 15 Loopback: loopback
        AcceptV4 permit 15 VPN tunnel: interface 42
        AcceptV4 permit 15 VPN program: app SvoRay.exe
        AcceptV4 permit 15 VPN program: app xray.exe
        AcceptV4 permit 15 VPN server: remote 203.0.113.10/32, proto 6, remote port 80
        AcceptV4 permit 15 VPN server: remote 203.0.113.10/32, proto 6, remote port 443
        AcceptV4 permit 15 VPN server: remote 203.0.113.10/32, proto 6, remote port 8443
        AcceptV4 permit 15 VPN server: remote 203.0.113.10/32, proto 17, remote port 443
        AcceptV4 permit 15 VPN server: remote 203.0.113.20/32
        AcceptV4 permit 15 DHCP: proto 17, local port 68, remote port 67
        AcceptV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 0.0.0.0/32
        AcceptV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 10.0.0.0/8
        AcceptV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 172.16.0.0/12
        AcceptV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 192.168.0.0/16
        AcceptV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 100.64.0.0/10
        AcceptV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 192.0.0.0/24
        AcceptV4 permit 15 DHCP server: proto 17, local port 67, remote port 68, remote 169.254.0.0/16
        AcceptV4 permit 12 Local network: remote 10.0.0.0/8
        AcceptV4 permit 12 Local network: remote 172.16.0.0/12
        AcceptV4 permit 12 Local network: remote 192.168.0.0/16
        AcceptV4 permit 12 Local network: remote 100.64.0.0/10
        AcceptV4 permit 12 Local network: remote 192.0.0.0/24
        AcceptV4 permit 12 Local network: remote 169.254.0.0/16
        AcceptV4 permit 12 Local network: remote 224.0.0.0/4
        AcceptV4 permit 12 Local network: remote 255.255.255.255/32
        AcceptV4 block 0 Everything else
        AcceptV6 permit 15 Loopback: loopback
        AcceptV6 permit 15 VPN tunnel: interface 42
        AcceptV6 permit 15 VPN program: app SvoRay.exe
        AcceptV6 permit 15 VPN program: app xray.exe
        AcceptV6 permit 15 VPN server: remote 2001:db8::10/128
        AcceptV6 permit 15 DHCP: proto 17, local port 546, remote port 547, remote fe80::/10
        AcceptV6 permit 15 DHCP server: proto 17, local port 547, remote port 546, remote fe80::/10
        AcceptV6 permit 12 Local network: remote fe80::/10
        AcceptV6 permit 12 Local network: remote fc00::/7
        AcceptV6 permit 12 Local network: remote ff00::/8
        AcceptV6 block 0 Everything else
        """;

    private static string Describe(KillSwitchCondition condition) => condition switch
    {
        KillSwitchCondition.Loopback => "loopback",
        KillSwitchCondition.Application app => $"app {Path.GetFileName(app.Path)}",
        KillSwitchCondition.Interface adapter => $"interface {adapter.Luid}",
        KillSwitchCondition.Protocol protocol => $"proto {protocol.Number}",
        KillSwitchCondition.LocalPort port => $"local port {port.Port}",
        KillSwitchCondition.RemotePort port => $"remote port {port.Port}",
        KillSwitchCondition.RemoteNetwork network => $"remote {network.Address}/{network.PrefixLength}",
        _ => condition.ToString(),
    };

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
}
