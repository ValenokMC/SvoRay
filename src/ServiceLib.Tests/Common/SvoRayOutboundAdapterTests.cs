using System.Globalization;
using System.Net.NetworkInformation;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// Which adapter TUN's core sends from, when a network that Windows prefers came up, when another
/// VPN carries the traffic, and the TUN MTU on networks that carry less than 1500 bytes.
/// All adapters are made up.
/// </summary>
public class SvoRayOutboundAdapterTests
{
    private static SvoRayAdapter Adapter(string name, string description, int index, string address,
        int? metric = null, bool gateway = true, NetworkInterfaceType type = NetworkInterfaceType.Ethernet, int mtu = 1500)
        => new(name, description, type, index, [address], gateway, metric, mtu);

    private static readonly SvoRayAdapter Ethernet = Adapter("Ethernet", "Realtek PCIe GbE Family Controller", 4, "192.168.1.20", 25);

    private static readonly SvoRayAdapter WiFi = Adapter("Wi-Fi", "Intel(R) Wi-Fi 6 AX201 160MHz", 7, "192.168.1.30", 35,
        type: NetworkInterfaceType.Wireless80211);

    private static readonly SvoRayAdapter WireGuard = Adapter("home", "WireGuard Tunnel", 12, "10.66.0.2", 5,
        type: (NetworkInterfaceType)53);

    private static readonly SvoRayAdapter Tailscale = Adapter("Tailscale", "Tailscale Tunnel", 15, "100.100.1.2", null, gateway: false,
        type: (NetworkInterfaceType)53);

    private static readonly SvoRayAdapter HyperVDefault = Adapter("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", 20,
        "172.20.0.1", gateway: false);

    private static readonly SvoRayAdapter OwnTun = Adapter("singbox_tun", "sing-box Tunnel", 30, "172.18.0.1", 0);

    #region Kinds

    [Test]
    [Arguments("home", "WireGuard Tunnel", ESvoRayAdapterKind.Vpn)]
    [Arguments("OpenVPN TAP-Windows6", "TAP-Windows Adapter V9", ESvoRayAdapterKind.Vpn)]
    [Arguments("OpenVPN Data Channel Offload", "OpenVPN Data Channel Offload", ESvoRayAdapterKind.Vpn)]
    [Arguments("Tailscale", "Tailscale Tunnel", ESvoRayAdapterKind.Vpn)]
    [Arguments("ZeroTier One [8056c2e21c000001]", "ZeroTier Virtual Port", ESvoRayAdapterKind.Vpn)]
    [Arguments("vpn0", "Wintun Userspace Tunnel", ESvoRayAdapterKind.Vpn)]
    [Arguments("vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter #2", ESvoRayAdapterKind.VirtualMachine)]
    [Arguments("VirtualBox Host-Only Network", "VirtualBox Host-Only Ethernet Adapter", ESvoRayAdapterKind.VirtualMachine)]
    [Arguments("Ethernet", "Realtek PCIe GbE Family Controller", ESvoRayAdapterKind.Physical)]
    [Arguments("Wi-Fi", "Intel(R) Wi-Fi 6 AX201 160MHz", ESvoRayAdapterKind.Physical)]
    [Arguments("Rostelecom", "Rostelecom", ESvoRayAdapterKind.Physical)]
    public void KindOf_ShouldTellVpnAndVirtualMachineAdaptersFromNetworks(string name, string description, ESvoRayAdapterKind kind)
    {
        SvoRayOutboundAdapter.KindOf(Adapter(name, description, 1, "192.0.2.1")).Should().Be(kind);
    }

    #endregion Kinds

    #region Choose

    [Test]
    public void Choose_ShouldKeepTheAdapterWindowsNamesAsBefore()
    {
        var adapters = new[] { WiFi, Ethernet, HyperVDefault };

        var choice = SvoRayOutboundAdapter.Choose(adapters, bestIndex: WiFi.Index);

        choice.Adapter.Should().BeSameAs(WiFi, "the best route as Windows reports it stays the choice");
        choice.ForeignVpn.Should().BeNull();
    }

    [Test]
    public void Choose_WhenAnotherVpnHoldsTheBestRouteShouldGoThroughItAndSaySo()
    {
        var adapters = new[] { WiFi, WireGuard };

        var choice = SvoRayOutboundAdapter.Choose(adapters, bestIndex: WireGuard.Index);

        choice.Adapter.Should().BeSameAs(WireGuard,
            "binding past another VPN would leak around it, or be blocked by its own kill switch");
        choice.ForeignVpn.Should().Be("WireGuard");
    }

    [Test]
    public void Choose_WithoutAUsableBestRouteShouldPreferANetworkWithTheLowestMetric()
    {
        // The best route is the cores' own TUN (left over), or Windows named nothing.
        var adapters = new[] { WireGuard, HyperVDefault, WiFi, Ethernet, OwnTun };

        SvoRayOutboundAdapter.Choose(adapters, bestIndex: OwnTun.Index).Adapter.Should().BeSameAs(Ethernet);
        SvoRayOutboundAdapter.Choose(adapters, bestIndex: null).Adapter.Should().BeSameAs(Ethernet);
        SvoRayOutboundAdapter.Choose(adapters, bestIndex: null).ForeignVpn.Should().BeNull();
    }

    [Test]
    public void Choose_FallbackShouldTakeAnotherVpnOnlyWhenNothingElseHasAGateway()
    {
        SvoRayOutboundAdapter.Choose([HyperVDefault, WireGuard], bestIndex: null).Adapter.Should().BeSameAs(WireGuard,
            "an adapter with a gateway is better than none, as before");
        SvoRayOutboundAdapter.Choose([HyperVDefault, Tailscale], bestIndex: null).Adapter.Should().BeNull(
            "no adapter with a gateway: no network");
    }

    [Test]
    public void Choose_WithoutMetricsShouldKeepTheOrderGiven()
    {
        var first = Adapter("Ethernet 2", "USB Ethernet", 8, "192.168.2.5");
        var second = Adapter("Ethernet", "Realtek PCIe GbE Family Controller", 4, "192.168.1.20");

        SvoRayOutboundAdapter.Choose([first, second], bestIndex: null).Adapter.Should().BeSameAs(first);
    }

    [Test]
    public void Choose_ShouldNeverTakeLoopbackOrASystemTunnel()
    {
        var loopback = Adapter("Loopback Pseudo-Interface 1", "Software Loopback Interface 1", 1, "127.0.0.1", 75,
            type: NetworkInterfaceType.Loopback);
        var teredo = Adapter("Teredo", "Teredo Tunneling Pseudo-Interface", 9, "192.0.2.9", 10, type: NetworkInterfaceType.Tunnel);

        SvoRayOutboundAdapter.Choose([loopback, teredo, WiFi], bestIndex: loopback.Index).Adapter.Should().BeSameAs(WiFi);
    }

    [Test]
    public void Choose_ExternalHyperVSwitchHoldingTheDefaultRouteIsANetwork()
    {
        var external = Adapter("vEthernet (External)", "Hyper-V Virtual Ethernet Adapter #3", 22, "192.168.1.40", 15);

        SvoRayOutboundAdapter.Choose([WireGuard, external, WiFi], bestIndex: null).Adapter.Should().BeSameAs(external);
    }

    #endregion Choose

    #region A better network after a change

    [Test]
    public void BetterThanBound_EthernetPluggedInWhileWiFiIsUpShouldBeTaken()
    {
        SvoRayOutboundAdapter.BetterThanBound([WiFi, Ethernet, OwnTun], WiFi.Addresses[0]).Should().BeSameAs(Ethernet);
    }

    [Test]
    public void BetterThanBound_ShouldStayWithTheBestOrAnEqualNetwork()
    {
        SvoRayOutboundAdapter.BetterThanBound([WiFi, Ethernet], Ethernet.Addresses[0]).Should().BeNull();

        var sameMetric = WiFi with { DefaultRouteMetric = Ethernet.DefaultRouteMetric };
        SvoRayOutboundAdapter.BetterThanBound([sameMetric, Ethernet], sameMetric.Addresses[0]).Should().BeNull(
            "a tie is no reason to drop every connection");
    }

    [Test]
    public void BetterThanBound_ShouldNeverMoveToOrAwayFromAnotherVpn()
    {
        SvoRayOutboundAdapter.BetterThanBound([WiFi, WireGuard], WiFi.Addresses[0]).Should().BeNull(
            "another VPN coming up is reported, not followed");
        SvoRayOutboundAdapter.BetterThanBound([WireGuard, Ethernet with { DefaultRouteMetric = 1 }], WireGuard.Addresses[0])
            .Should().BeNull("bound to another VPN at connect: left as it is until that network goes");
    }

    [Test]
    public void BetterThanBound_ShouldDoNothingWithoutWhatItNeeds()
    {
        SvoRayOutboundAdapter.BetterThanBound([WiFi, Ethernet], null).Should().BeNull();
        SvoRayOutboundAdapter.BetterThanBound([WiFi, Ethernet], "192.0.2.77").Should().BeNull("the bound address is gone: the reconnect for that runs");
        SvoRayOutboundAdapter.BetterThanBound([WiFi with { DefaultRouteMetric = null }, Ethernet], WiFi.Addresses[0])
            .Should().BeNull("without the bound adapter's metric nothing can be compared");
        SvoRayOutboundAdapter.BetterThanBound([WiFi, OwnTun], WiFi.Addresses[0]).Should().BeNull("the cores' own TUN is never a network");
        SvoRayOutboundAdapter.BetterThanBound([WiFi, HyperVDefault], WiFi.Addresses[0]).Should().BeNull(
            "an idle virtual machine adapter is not a network");

        var external = HyperVDefault with { DefaultRouteMetric = 1, HasIPv4Gateway = true };
        SvoRayOutboundAdapter.BetterThanBound([WiFi, external], WiFi.Addresses[0]).Should().BeSameAs(external,
            "a Hyper-V adapter with the default route is the PC's network");
    }

    #endregion A better network after a change

    #region Another VPN

    [Test]
    public void ForeignVpnHoldingDefaultRoute_ShouldNameAVpnWithTheLowestDefaultRoute()
    {
        SvoRayOutboundAdapter.ForeignVpnHoldingDefaultRoute([WiFi, WireGuard, OwnTun]).Should().Be("WireGuard");
        SvoRayOutboundAdapter.ForeignVpnHoldingDefaultRoute([WiFi, Ethernet, Tailscale, OwnTun]).Should().BeNull(
            "a VPN without the default route (Tailscale without an exit node) carries only its own network");
        SvoRayOutboundAdapter.ForeignVpnHoldingDefaultRoute([WiFi, WireGuard with { DefaultRouteMetric = 50 }]).Should().BeNull();
        SvoRayOutboundAdapter.ForeignVpnHoldingDefaultRoute([OwnTun]).Should().BeNull("SvoRay's own TUN is not another VPN");
    }

    [Test]
    public void ForeignVpnNotice_ShouldFitTheTitleBar()
    {
        // The title bar's notice pill has room for about 40 characters at the default width.
        foreach (var culture in new[] { CultureInfo.InvariantCulture, new CultureInfo("ru") })
        {
            var text = string.Format(ResUI.ResourceManager.GetString(nameof(ResUI.SvoRayForeignVpnRoute), culture)!, "TAP-Windows");
            text.Length.Should().BeLessThanOrEqualTo(42, culture.Name);
            text.Should().Contain("TAP-Windows");
        }
    }

    #endregion Another VPN

    #region TUN MTU

    [Test]
    [Arguments(null, 1500)]
    [Arguments(0, 1500)]
    [Arguments(-1, 1500)]
    [Arguments(1500, 1500)]
    [Arguments(9000, 1500)]
    [Arguments(1492, 1412)]
    [Arguments(1480, 1400)]
    [Arguments(1428, 1348)]
    [Arguments(1300, 1280)]
    [Arguments(576, 1280)]
    public void TunMtu_ShouldShrinkOnlyBelow1500(int? adapterMtu, int expected)
    {
        SvoRayTunMtu.For(adapterMtu).Should().Be(expected);
    }

    #endregion TUN MTU
}
