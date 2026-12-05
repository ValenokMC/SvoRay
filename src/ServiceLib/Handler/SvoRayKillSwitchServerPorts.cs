namespace ServiceLib.Handler;

/// <summary>
/// The ports and transport protocols a server profile connects to, for the kill switch's
/// "VPN server" allowance.
/// </summary>
/// <remarks>
/// The cores, SvoRay and the FreeTurn client have an allowance of their own as programs, so this one
/// matters to them only when Windows cannot name one of them; it is what any other program may use
/// to reach the server. Where the port set cannot be told for sure from the profile, the answer is
/// null and the server stays allowed on every port: a narrower allowance must never cut off a
/// connection that works. That covers SOCKS (UDP goes to a port the server names at run time),
/// Hysteria2 with port hopping or a realm (NAT traversal through a rendezvous server), WireGuard
/// through FreeTurn (the VK call relay carries it), XHTTP with separate download settings, a
/// transport SvoRay does not know, and custom configs, outbounds, groups and chains.
/// </remarks>
public static class SvoRayKillSwitchServerPorts
{
    private static readonly string[] TcpTransports = ["", "raw", "tcp", "ws", "grpc", "httpupgrade"];

    public static IReadOnlyList<KillSwitchPort>? For(ProfileItem? server)
    {
        if (server is null || server.Port is <= 0 or > ushort.MaxValue)
        {
            return null;
        }
        var port = (ushort)server.Port;
        var extra = server.GetProtocolExtra();

        return server.ConfigType switch
        {
            EConfigType.VMess or EConfigType.VLESS or EConfigType.Trojan => ForTransport(server, port),
            EConfigType.Shadowsocks => Both(port),
            EConfigType.HTTP or EConfigType.Anytls => [Tcp(port)],
            EConfigType.Naive => extra.NaiveQuic == true ? Both(port) : [Tcp(port)],
            EConfigType.Hysteria2 => extra.Ports.IsNullOrEmpty() && extra.Hy2RealmUrl.IsNullOrEmpty() ? [Udp(port)] : null,
            EConfigType.TUIC => [Udp(port)],
            EConfigType.WireGuard => extra.FreeTurnLink.IsNullOrEmpty() ? [Udp(port)] : null,
            // HTTP/3 with a fallback to HTTP/2.
            EConfigType.MASQUE => Both(port),
            _ => null,
        };
    }

    private static IReadOnlyList<KillSwitchPort>? ForTransport(ProfileItem server, ushort port)
    {
        var network = (server.Network ?? "").Trim().ToLowerInvariant();
        if (TcpTransports.Contains(network))
        {
            return [Tcp(port)];
        }
        return network switch
        {
            "kcp" => [Udp(port)],
            // XHTTP may run over HTTP/3; with download settings it fetches from another endpoint.
            "xhttp" => (server.GetTransportExtra().XhttpExtra ?? "").Contains("downloadSettings", StringComparison.OrdinalIgnoreCase)
                ? null
                : Both(port),
            _ => null,
        };
    }

    private static KillSwitchPort Tcp(ushort port) => new(KillSwitchPort.Tcp, port);

    private static KillSwitchPort Udp(ushort port) => new(KillSwitchPort.Udp, port);

    private static KillSwitchPort[] Both(ushort port) => [Tcp(port), Udp(port)];
}
