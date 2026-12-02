using ServiceLib.Common;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayNetworkChangeTests
{
    private static readonly SvoRayNetworkChange.LocalAddress Home = new("192.168.110.20", true);
    private static readonly SvoRayNetworkChange.LocalAddress Hotspot = new("10.73.140.30", true);
    private static readonly SvoRayNetworkChange.LocalAddress Virtual = new("172.28.0.1", false);

    [Test]
    public void NeedsReconnect_ShouldFollowTheBoundAddress()
    {
        SvoRayNetworkChange.NeedsReconnect(Home.Address, [Home, Virtual]).Should().BeFalse("the address is still there");
        SvoRayNetworkChange.NeedsReconnect(Home.Address, [Home, Hotspot]).Should().BeFalse("a second network changes nothing");
        SvoRayNetworkChange.NeedsReconnect(Home.Address, [Hotspot, Virtual]).Should().BeTrue("the computer moved");
    }

    [Test]
    public void NeedsReconnect_ShouldWaitForANetwork()
    {
        SvoRayNetworkChange.NeedsReconnect(Home.Address, []).Should().BeFalse();
        SvoRayNetworkChange.NeedsReconnect(Home.Address, [Virtual]).Should().BeFalse("an adapter without a gateway leads nowhere");
        SvoRayNetworkChange.NeedsReconnect(null, [Virtual]).Should().BeFalse();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public void NeedsReconnect_ShouldBindACoreStartedBeforeTheNetwork(string? bound)
    {
        SvoRayNetworkChange.NeedsReconnect(bound, [Hotspot]).Should().BeTrue();
    }

    [Test]
    public void Signature_ShouldDependOnlyOnUsableNetworks()
    {
        SvoRayNetworkChange.Signature([Home, Hotspot]).Should().Be(SvoRayNetworkChange.Signature([Hotspot, Virtual, Home]));
        SvoRayNetworkChange.Signature([Home]).Should().NotBe(SvoRayNetworkChange.Signature([Hotspot]));
    }

    [Test]
    public void TunnelAdapters_ShouldBeRecognised()
    {
        SvoRayNetworkChange.IsTunnelAdapter("xray_tun").Should().BeTrue();
        SvoRayNetworkChange.IsTunnelAdapter("singbox_tun").Should().BeTrue();
        SvoRayNetworkChange.IsTunnelAdapter("Wi-Fi").Should().BeFalse();
    }
}
