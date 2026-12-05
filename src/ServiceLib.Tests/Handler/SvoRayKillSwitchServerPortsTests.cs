using ServiceLib.Handler;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// Which ports of a server the kill switch narrows its allowance to, and which server types keep
/// the allowance on every port because their ports cannot be told from the profile.
/// </summary>
public class SvoRayKillSwitchServerPortsTests
{
    private static ProfileItem Server(EConfigType type, string network = "", int port = 443) =>
        new() { ConfigType = type, Address = "203.0.113.10", Port = port, Network = network };

    private static ProfileItem WithProtocol(ProfileItem server, ProtocolExtraItem extra)
    {
        server.SetProtocolExtra(extra);
        return server;
    }

    private static string Describe(IReadOnlyList<KillSwitchPort>? ports) =>
        ports is null ? "any" : string.Join(" ", ports);

    [Test]
    [Arguments(EConfigType.VLESS, "", "tcp/443")]
    [Arguments(EConfigType.VLESS, "raw", "tcp/443")]
    [Arguments(EConfigType.VLESS, "tcp", "tcp/443")]
    [Arguments(EConfigType.VLESS, "ws", "tcp/443")]
    [Arguments(EConfigType.VMess, "grpc", "tcp/443")]
    [Arguments(EConfigType.Trojan, "httpupgrade", "tcp/443")]
    [Arguments(EConfigType.VLESS, "kcp", "udp/443")]
    [Arguments(EConfigType.VLESS, "xhttp", "tcp/443 udp/443")]
    [Arguments(EConfigType.VLESS, "quic", "any")]
    [Arguments(EConfigType.VLESS, "hysteria", "any")]
    [Arguments(EConfigType.Shadowsocks, "", "tcp/443 udp/443")]
    [Arguments(EConfigType.HTTP, "", "tcp/443")]
    [Arguments(EConfigType.Anytls, "", "tcp/443")]
    [Arguments(EConfigType.Naive, "", "tcp/443")]
    [Arguments(EConfigType.MASQUE, "", "tcp/443 udp/443")]
    [Arguments(EConfigType.Hysteria2, "", "udp/443")]
    [Arguments(EConfigType.TUIC, "", "udp/443")]
    [Arguments(EConfigType.WireGuard, "", "udp/443")]
    [Arguments(EConfigType.SOCKS, "", "any")]
    [Arguments(EConfigType.Custom, "", "any")]
    [Arguments(EConfigType.Outbound, "", "any")]
    [Arguments(EConfigType.PolicyGroup, "", "any")]
    [Arguments(EConfigType.ProxyChain, "", "any")]
    public void For_ShouldGiveThePortsTheServerTypeUses(EConfigType type, string network, string expected)
    {
        Describe(SvoRayKillSwitchServerPorts.For(Server(type, network))).Should().Be(expected);
    }

    [Test]
    public void For_ShouldKeepEveryPortWhenThePortsCannotBeKnown()
    {
        ProfileItem?[] unknown =
        [
            null,
            Server(EConfigType.VLESS, port: 0),
            Server(EConfigType.VLESS, port: 70000),
            // Port hopping and NAT traversal through a rendezvous server.
            WithProtocol(Server(EConfigType.Hysteria2), new ProtocolExtraItem { Ports = "20000-30000" }),
            WithProtocol(Server(EConfigType.Hysteria2), new ProtocolExtraItem { Hy2RealmUrl = "realm://token@rendezvous.example.com/name" }),
            // The VK call relay carries WireGuard.
            WithProtocol(Server(EConfigType.WireGuard), new ProtocolExtraItem { FreeTurnLink = "freeturn://example" }),
        ];
        var xhttp = Server(EConfigType.VLESS, "xhttp");
        xhttp.SetTransportExtra(new TransportExtraItem
        {
            XhttpExtra = """{"downloadSettings":{"address":"203.0.113.11","port":8443}}""",
        });

        foreach (var server in unknown.Append(xhttp))
        {
            SvoRayKillSwitchServerPorts.For(server).Should().BeNull(server?.ConfigType.ToString() ?? "no server");
        }
    }

    [Test]
    public void For_ShouldFollowTheProfileOptions()
    {
        Describe(SvoRayKillSwitchServerPorts.For(WithProtocol(Server(EConfigType.Naive, port: 8443), new ProtocolExtraItem { NaiveQuic = true })))
            .Should().Be("tcp/8443 udp/8443");
        // A Hysteria2 server on a single port, with obfuscation only.
        Describe(SvoRayKillSwitchServerPorts.For(WithProtocol(Server(EConfigType.Hysteria2, port: 8443), new ProtocolExtraItem { SalamanderPass = "x" })))
            .Should().Be("udp/8443");
        // AmneziaWG: the relay in SvoRay sends to the server's own port.
        Describe(SvoRayKillSwitchServerPorts.For(WithProtocol(Server(EConfigType.WireGuard, port: 51820), new ProtocolExtraItem { AwgJc = 4 })))
            .Should().Be("udp/51820");

        var xhttp = Server(EConfigType.VLESS, "xhttp");
        xhttp.SetTransportExtra(new TransportExtraItem { XhttpExtra = """{"xPaddingBytes":"100-1000"}""" });
        Describe(SvoRayKillSwitchServerPorts.For(xhttp)).Should().Be("tcp/443 udp/443");
    }
}
