using ServiceLib.Handler;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The kill switch with the core's own failover (<see cref="SvoRayAutoFailover"/>): the core may
/// move to a standby at any moment, so the "VPN server" allowance covers the server in use and
/// every standby, each on its own ports - and no other server.
/// </summary>
[NotInParallel("SvoRayKillSwitch")]
public class SvoRayAutoFailoverKillSwitchTests : IDisposable
{
    private static readonly IPAddress Current = IPAddress.Parse("203.0.113.10");
    private static readonly IPAddress StandbyA = IPAddress.Parse("203.0.113.11");
    private static readonly IPAddress StandbyB6 = IPAddress.Parse("2001:db8::11");
    private static readonly IPAddress StandbyNoPorts = IPAddress.Parse("203.0.113.12");
    private static readonly IPAddress NotAStandby = IPAddress.Parse("203.0.113.99");

    public SvoRayAutoFailoverKillSwitchTests() => SvoRayServerAddresses.Reset();

    public void Dispose() => SvoRayServerAddresses.Reset();

    private static KillSwitchPort Tcp(ushort port) => new(KillSwitchPort.Tcp, port);

    private static KillSwitchPort Udp(ushort port) => new(KillSwitchPort.Udp, port);

    private static Task<IPAddress[]> NoLookup(string host) => throw new InvalidOperationException($"unexpected lookup of {host}");

    [Test]
    public async Task Plan_AllowsTheServerAndEveryStandby_AndNothingElse()
    {
        await SvoRayServerAddresses.ResolveAsync(Current.ToString(), NoLookup, preferKnown: false, ports: [Tcp(443)]);
        await SvoRayServerAddresses.ResolveStandbysAsync(
        [
            (StandbyA.ToString(), [Tcp(8443)]),
            (StandbyB6.ToString(), [Udp(443)]),
            (StandbyNoPorts.ToString(), null),
            ("", [Tcp(1)]),
        ], NoLookup, preferKnown: false);

        var plan = SvoRayKillSwitch.Plan([], [], SvoRayKillSwitch.FindServerNetworks(), SvoRayKillSwitch.FindServerPorts());

        var servers = plan.Where(f => f.Name == "VPN server").ToList();
        var allowed = servers
            .Select(f => f.Conditions.OfType<KillSwitchCondition.RemoteNetwork>().Single().Address)
            .Distinct()
            .ToList();
        allowed.Should().BeEquivalentTo(new[] { Current, StandbyA, StandbyB6, StandbyNoPorts });
        allowed.Should().NotContain(NotAStandby);

        PortsOf(servers, Current).Should().Contain(443).And.NotContain(8443);
        PortsOf(servers, StandbyA).Should().Contain(8443);
        PortsOf(servers, StandbyB6).Should().Contain(443);
        servers.Where(f => Address(f).Equals(StandbyNoPorts))
            .Should().OnlyContain(f => !f.Conditions.OfType<KillSwitchCondition.RemotePort>().Any(),
                "a server whose ports are unknown stays allowed on every port");
    }

    [Test]
    public async Task Plan_WithoutStandbys_AllowsTheServerOnly()
    {
        await SvoRayServerAddresses.ResolveAsync(Current.ToString(), NoLookup, preferKnown: false, ports: [Tcp(443)]);
        await SvoRayServerAddresses.ResolveStandbysAsync([], NoLookup, preferKnown: false);

        var plan = SvoRayKillSwitch.Plan([], [], SvoRayKillSwitch.FindServerNetworks(), SvoRayKillSwitch.FindServerPorts());

        plan.Where(f => f.Name == "VPN server").Select(Address).Distinct().Should().Equal(Current);
    }

    [Test]
    public async Task ResolveStandbys_UsesTheLastAnswerWhileTheKillSwitchHolds()
    {
        await SvoRayServerAddresses.ResolveStandbysAsync([("standby.example.com", [Tcp(443)])],
            _ => Task.FromResult(new[] { StandbyA }), preferKnown: false);
        await SvoRayServerAddresses.ResolveStandbysAsync([("standby.example.com", [Tcp(443)])],
            NoLookup, preferKnown: true);

        SvoRayServerAddresses.Standbys.Should().ContainSingle()
            .Which.Addresses.Should().Equal(StandbyA);
        SvoRayServerAddresses.KnownFor("standby.example.com").Should().Equal(StandbyA);
    }

    [Test]
    public async Task ResolveStandbys_LeavesOutANameThatFindsNothing()
    {
        await SvoRayServerAddresses.ResolveStandbysAsync([("gone.example.com", [Tcp(443)])],
            _ => Task.FromResult(Array.Empty<IPAddress>()), preferKnown: false);

        SvoRayServerAddresses.Standbys.Should().BeEmpty();
    }

    [Test]
    public void PortsByAddress_MergesServersAtTheSameAddress()
    {
        var merged = SvoRayServerAddresses.PortsByAddress(
        [
            ([Current], [Tcp(443)]),
            ([Current, StandbyA], [Udp(443), Tcp(443)]),
            ([StandbyNoPorts], [Tcp(80)]),
            ([StandbyNoPorts], null),
        ]);

        merged[Current].Should().BeEquivalentTo(new[] { Tcp(443), Udp(443) });
        merged[StandbyA].Should().BeEquivalentTo(new[] { Udp(443), Tcp(443) });
        merged.Should().NotContainKey(StandbyNoPorts, "one server there with unknown ports keeps every port open");
    }

    private static IPAddress Address(KillSwitchFilter filter) =>
        filter.Conditions.OfType<KillSwitchCondition.RemoteNetwork>().Single().Address;

    private static List<ushort> PortsOf(IEnumerable<KillSwitchFilter> servers, IPAddress address) =>
        servers.Where(f => Address(f).Equals(address))
            .SelectMany(f => f.Conditions.OfType<KillSwitchCondition.RemotePort>())
            .Select(p => p.Port)
            .Distinct()
            .ToList();
}
