using System.Text.Json.Nodes;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The default TLS fingerprint: a node that names none (a Reality link without fp) gets the
/// config's default, and sing-box turns uTLS on for it - Reality needs it there.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayFingerprintTests
{
    private const string RealityKey = "iAhl0UhVWHvBUuVGyTPbsvaSuzN9cgqFKSyP8hfuZ2k";

    private const string RealityNoFp =
        "vless://11111111-2222-3333-4444-555555555555@example.com:443?encryption=none&flow=xtls-rprx-vision"
        + "&security=reality&sni=www.example.com&pbk=" + RealityKey + "&sid=ab&type=tcp#x";

    private const string TlsNoFp =
        "vless://11111111-2222-3333-4444-555555555555@example.com:443?encryption=none&security=tls"
        + "&sni=example.com&type=ws&host=example.com&path=%2Fws#x";

    private static JsonNode ProxyOutbound(string link, ECoreType core, string? defaultFingerprint)
    {
        var config = CoreConfigTestFactory.CreateConfig(core);
        config.CoreBasicItem.DefFingerprint = defaultFingerprint!;
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = FmtHandler.ResolveConfig(link, out var msg);
        node.Should().NotBeNull(msg);
        node!.IndexId = "fp";
        node.CoreType = core;
        node.Fingerprint.Should().BeNullOrEmpty("the link names no fingerprint");
        var context = CoreConfigTestFactory.CreateContext(config, node, core);
        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue(result.Msg);
        var root = JsonNode.Parse(result.Data!.ToString()!)!;
        return root["outbounds"]!.AsArray().First(o => o!["tag"]!.GetValue<string>() == Global.ProxyTag)!;
    }

    [Test]
    public void Xray_RealityWithoutFp_ShouldCarryTheDefaultFingerprint()
    {
        var outbound = ProxyOutbound(RealityNoFp, ECoreType.Xray, Global.DefaultFingerprint);

        outbound["streamSettings"]!["realitySettings"]!["fingerprint"]!.GetValue<string>().Should().Be("chrome");
    }

    [Test]
    public void Singbox_RealityWithoutFp_ShouldEnableUtlsWithTheDefaultFingerprint()
    {
        var outbound = ProxyOutbound(RealityNoFp, ECoreType.sing_box, Global.DefaultFingerprint);

        var utls = outbound["tls"]!["utls"]!;
        utls["enabled"]!.GetValue<bool>().Should().BeTrue();
        utls["fingerprint"]!.GetValue<string>().Should().Be("chrome");
    }

    [Test]
    public void Singbox_RealityWithEmptyDefault_ShouldStillEnableUtls()
    {
        // The user cleared the default: Reality does not work in sing-box without uTLS.
        var outbound = ProxyOutbound(RealityNoFp, ECoreType.sing_box, string.Empty);

        var utls = outbound["tls"]!["utls"]!;
        utls["enabled"]!.GetValue<bool>().Should().BeTrue();
        utls["fingerprint"]!.GetValue<string>().Should().Be(Global.DefaultFingerprint);
    }

    [Test]
    public void Singbox_TlsWithoutFp_ShouldUseTheConfiguredDefault()
    {
        var outbound = ProxyOutbound(TlsNoFp, ECoreType.sing_box, "firefox");

        outbound["tls"]!["utls"]!["fingerprint"]!.GetValue<string>().Should().Be("firefox");
    }

    [Test]
    public void Singbox_TlsWithoutFpAndWithEmptyDefault_ShouldLeaveUtlsOff()
    {
        var outbound = ProxyOutbound(TlsNoFp, ECoreType.sing_box, string.Empty);

        outbound["tls"]!.AsObject().ContainsKey("utls").Should().BeFalse();
    }

    [Test]
    public void Singbox_NodeFingerprint_ShouldWinOverTheDefault()
    {
        var link = RealityNoFp.Replace("&sid=ab", "&sid=ab&fp=safari");

        var config = CoreConfigTestFactory.CreateConfig(ECoreType.sing_box);
        config.CoreBasicItem.DefFingerprint = "firefox";
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = FmtHandler.ResolveConfig(link, out _)!;
        node.IndexId = "fp2";
        node.CoreType = ECoreType.sing_box;
        var result = new CoreConfigSingboxService(CoreConfigTestFactory.CreateContext(config, node, ECoreType.sing_box))
            .GenerateClientConfigContent();
        var proxy = JsonNode.Parse(result.Data!.ToString()!)!["outbounds"]!.AsArray()
            .First(o => o!["tag"]!.GetValue<string>() == Global.ProxyTag)!;
        proxy["tls"]!["utls"]!["fingerprint"]!.GetValue<string>().Should().Be("safari");
    }

    [Test]
    public void Singbox_Hysteria2WithoutFp_ShouldNotGetUtls()
    {
        // QUIC protocols keep what the node names; the default does not apply to them.
        const string link = "hysteria2://secret@example.com:443?sni=example.com#x";
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.sing_box);
        config.CoreBasicItem.DefFingerprint = Global.DefaultFingerprint;
        config.HysteriaItem = new HysteriaItem { UpMbps = 0, DownMbps = 0, HopInterval = 30 };
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = FmtHandler.ResolveConfig(link, out _)!;
        node.IndexId = "hy2";
        node.StreamSecurity = Global.StreamSecurity;
        node.CoreType = ECoreType.sing_box;
        var result = new CoreConfigSingboxService(CoreConfigTestFactory.CreateContext(config, node, ECoreType.sing_box))
            .GenerateClientConfigContent();
        result.Success.Should().BeTrue(result.Msg);
        var proxy = JsonNode.Parse(result.Data!.ToString()!)!["outbounds"]!.AsArray()
            .First(o => o!["tag"]!.GetValue<string>() == Global.ProxyTag)!;

        proxy["tls"]!.AsObject().ContainsKey("utls").Should().BeFalse();
    }
}
