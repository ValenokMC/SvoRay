namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The server editor of the Servers page must show each protocol exactly the parts
/// AddServerWindow.InitializeData shows (v2rayN), and turn off the same controls.
/// </summary>
public class SvoRayServerEditorLayoutTests
{
    [Test]
    [Arguments(EConfigType.VMess, true, true, true, true, true, true, true, false)]
    [Arguments(EConfigType.Shadowsocks, true, true, true, true, true, true, true, false)]
    [Arguments(EConfigType.SOCKS, true, true, true, true, true, true, true, false)]
    [Arguments(EConfigType.HTTP, true, true, true, true, true, true, true, false)]
    [Arguments(EConfigType.VLESS, true, true, true, true, true, true, true, true)]
    [Arguments(EConfigType.Trojan, true, true, true, true, true, true, true, true)]
    [Arguments(EConfigType.Hysteria2, false, true, true, true, false, false, true, false)]
    [Arguments(EConfigType.TUIC, false, true, false, false, false, true, true, false)]
    [Arguments(EConfigType.WireGuard, false, false, true, true, true, true, true, false)]
    [Arguments(EConfigType.Anytls, false, true, false, false, true, true, true, true)]
    [Arguments(EConfigType.Naive, false, true, false, false, false, false, false, false)]
    [Arguments(EConfigType.MASQUE, false, true, true, true, false, false, true, false)]
    public void For_ShouldMatchAddServerWindow(EConfigType type, bool transport, bool tls, bool finalmask,
        bool coreType, bool fingerprint, bool alpn, bool allowInsecure, bool reality)
    {
        var layout = SvoRayServerEditorLayout.For(type);

        layout.ShowTransport.Should().Be(transport);
        layout.ShowTls.Should().Be(tls);
        layout.ShowFinalmask.Should().Be(finalmask);
        layout.CoreTypeEnabled.Should().Be(coreType);
        layout.FingerprintEnabled.Should().Be(fingerprint);
        layout.AlpnEnabled.Should().Be(alpn);
        layout.AllowInsecureEnabled.Should().Be(allowInsecure);
        layout.StreamSecurities.Should().Equal(reality
            ? ["", Global.StreamSecurity, Global.StreamSecurityReality]
            : new[] { "", Global.StreamSecurity });
    }

    [Test]
    public void For_ShouldCoverEveryProtocolOfTheAddMenu()
    {
        foreach (var type in SvoRayServerRows.ManualProtocols)
        {
            SvoRayServerEditorLayout.For(type).ConfigType.Should().Be(type);
        }
    }

    [Test]
    public void TransportFields_ShouldFallBackToRawAsV2rayNDoes()
    {
        SvoRayServerEditorLayout.TransportFields("ws").Should().Be(ESvoRayTransportFields.Ws);
        SvoRayServerEditorLayout.TransportFields("httpupgrade").Should().Be(ESvoRayTransportFields.HttpUpgrade);
        SvoRayServerEditorLayout.TransportFields("xhttp").Should().Be(ESvoRayTransportFields.Xhttp);
        SvoRayServerEditorLayout.TransportFields("grpc").Should().Be(ESvoRayTransportFields.Grpc);
        SvoRayServerEditorLayout.TransportFields("kcp").Should().Be(ESvoRayTransportFields.Kcp);
        SvoRayServerEditorLayout.TransportFields("raw").Should().Be(ESvoRayTransportFields.Raw);
        SvoRayServerEditorLayout.TransportFields(null).Should().Be(ESvoRayTransportFields.Raw);
        SvoRayServerEditorLayout.TransportFields("tcp-legacy").Should().Be(ESvoRayTransportFields.Raw);
    }

    [Test]
    public void TransportFields_ShouldNameEveryNetworkV2rayNOffers()
    {
        Global.Networks.Select(SvoRayServerEditorLayout.TransportFields).Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void ShowRawHttpFields_ShouldNeedRawWithHttpCamouflage()
    {
        SvoRayServerEditorLayout.ShowRawHttpFields("raw", Global.RawHeaderHttp).Should().BeTrue();
        SvoRayServerEditorLayout.ShowRawHttpFields("", Global.RawHeaderHttp).Should().BeTrue();
        SvoRayServerEditorLayout.ShowRawHttpFields("raw", Global.None).Should().BeFalse();
        SvoRayServerEditorLayout.ShowRawHttpFields("ws", Global.RawHeaderHttp).Should().BeFalse();
    }

    [Test]
    public void SecurityFields_ShouldShowTlsOrRealityOrNeither()
    {
        SvoRayServerEditorLayout.SecurityFields("tls").Should().Be((true, false));
        SvoRayServerEditorLayout.SecurityFields("reality").Should().Be((false, true));
        SvoRayServerEditorLayout.SecurityFields("").Should().Be((false, false));
        SvoRayServerEditorLayout.SecurityFields(null).Should().Be((false, false));
    }
}
