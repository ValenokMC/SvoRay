using ServiceLib.Handler.Fmt;

namespace ServiceLib.Tests.Fmt;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>FreeTurn links: reading them into a WireGuard profile, sharing them again, the client's command line.</summary>
[NotInParallel(nameof(SvoRayFreeTurnFmtTests))]
public class SvoRayFreeTurnFmtTests
{
    // Documentation addresses and made-up keys only.
    private const string WireGuardConfig =
        "[Interface]\nPrivateKey = test-private-key\nAddress = 10.13.13.2/32\nDNS = 1.1.1.1\nMTU = 1280\n\n" +
        "[Peer]\nPublicKey = test-public-key\nAllowedIPs = 0.0.0.0/0, ::/0\nEndpoint = 127.0.0.1:9000\n";

    private static readonly string ObfKey = new('a', 64);

    internal static string Encode(JsonObject payload)
    {
        var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
        return "freeturn://" + Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    internal static JsonObject Payload(string? wg = WireGuardConfig)
    {
        var json = new JsonObject
        {
            ["v"] = 1,
            ["provider"] = "vk",
            ["peer"] = "203.0.113.10:56000",
            ["transport"] = "tcp",
            ["mode"] = "udp",
            ["obf"] = "rtpopus",
            ["key"] = ObfKey,
            ["n"] = 1,
            ["cid"] = "laptop-01",
            ["name"] = "Test server",
        };
        if (wg is not null)
        {
            json["wg"] = wg;
        }
        return json;
    }

    [Test]
    public void Resolve_LinkWithWireGuard_ShouldGiveAWireGuardProfileForTheServer()
    {
        var item = FmtHandler.ResolveConfig(Encode(Payload()), out var msg);

        item.Should().NotBeNull(msg);
        item!.ConfigType.Should().Be(EConfigType.WireGuard);
        item.Remarks.Should().Be("Test server");
        item.Address.Should().Be("203.0.113.10");
        item.Port.Should().Be(56000);
        item.Password.Should().Be("test-private-key");

        var extra = item.GetProtocolExtra();
        extra.WgPublicKey.Should().Be("test-public-key");
        extra.WgInterfaceAddress.Should().Be("10.13.13.2/32");
        extra.WgMtu.Should().Be(1280);
        extra.FreeTurnCallLink.Should().BeNull();
        SvoRayFreeTurnFmt.IsFreeTurn(item).Should().BeTrue();

        var link = SvoRayFreeTurnFmt.GetLink(item);
        link.Should().NotBeNull();
        link!.Peer.Should().Be("203.0.113.10:56000");
        link.ClientId.Should().Be("laptop-01");
        link.WireGuardConfig.Should().BeNull("the WireGuard config lives in the profile's own fields");
        extra.FreeTurnLink.Should().NotContain("wg");
    }

    [Test]
    public void Resolve_LinkWithCallLink_ShouldKeepIt()
    {
        var payload = Payload();
        payload["vk"] = "https://vk.com/call/join/test-call";

        var item = SvoRayFreeTurnFmt.Resolve(Encode(payload), out _);

        item!.GetProtocolExtra().FreeTurnCallLink.Should().Be("https://vk.com/call/join/test-call");
    }

    [Test]
    public void Resolve_BrokenCallLink_ShouldDropOnlyTheCallLink()
    {
        var payload = Payload();
        payload["vk"] = "https://vk.com/call/join/a b";

        var item = SvoRayFreeTurnFmt.Resolve(Encode(payload), out _);

        item.Should().NotBeNull();
        item!.GetProtocolExtra().FreeTurnCallLink.Should().BeNull();
    }

    [Test]
    public void Resolve_ConfigWithoutEndpoint_ShouldStillGiveAProfile()
    {
        var wg = WireGuardConfig.Replace("Endpoint = 127.0.0.1:9000\n", string.Empty);

        var item = SvoRayFreeTurnFmt.Resolve(Encode(Payload(wg)), out var msg);

        item.Should().NotBeNull(msg);
        item!.GetProtocolExtra().WgPublicKey.Should().Be("test-public-key");
    }

    [Test]
    public void Resolve_TcpMode_ShouldBeRefusedWithItsOwnReason()
    {
        var payload = Payload(wg: null);
        payload["mode"] = "tcp";

        SvoRayFreeTurnFmt.Resolve(Encode(payload), out var msg).Should().BeNull();

        msg.Should().Be(ResUI.SvoRayFreeTurnTcpModeUnsupported);
    }

    [Test]
    public void Resolve_LinkWithoutWireGuard_ShouldBeRefused()
    {
        SvoRayFreeTurnFmt.Resolve(Encode(Payload(wg: null)), out var msg).Should().BeNull();

        msg.Should().Be(ResUI.SvoRayFreeTurnNoWireGuard);
    }

    [Test]
    public void Resolve_AmneziaDecoys_ShouldBeRefused()
    {
        var wg = WireGuardConfig.Replace("MTU = 1280\n", "MTU = 1280\nJc = 4\nJmin = 40\nJmax = 70\n");

        SvoRayFreeTurnFmt.Resolve(Encode(Payload(wg)), out var msg).Should().BeNull();

        msg.Should().Be(ResUI.SvoRayFreeTurnAmneziaUnsupported);
    }

    [Test]
    [Arguments("peer", "203.0.113.10:56000 -debug")]
    [Arguments("peer", "203.0.113.10")]
    [Arguments("peer", "-listen=0.0.0.0:1:2")]
    [Arguments("provider", "telegram")]
    [Arguments("transport", "quic")]
    [Arguments("obf", "rot13")]
    [Arguments("key", "not-hex")]
    [Arguments("cid", "id with space")]
    [Arguments("dns", "system")]
    [Arguments("dnss", "8.8.8.8,-debug")]
    public void TryParse_ValueOfTheWrongShape_ShouldRefuseTheLink(string key, string value)
    {
        var payload = Payload();
        payload[key] = value;

        SvoRayFreeTurnLink.TryParse(Encode(payload), out var link, out _).Should().BeFalse();
        link.Should().BeNull();
    }

    [Test]
    [Arguments("freeturn://")]
    [Arguments("freeturn://!!!")]
    [Arguments("vless://example")]
    public void TryParse_NotALink_ShouldBeFalse(string text)
    {
        SvoRayFreeTurnLink.TryParse(text, out _, out _).Should().BeFalse();
    }

    [Test]
    public void TryParse_UnknownVersion_ShouldBeFalse()
    {
        var payload = Payload();
        payload["v"] = 2;

        SvoRayFreeTurnLink.TryParse(Encode(payload), out _, out _).Should().BeFalse();
    }

    [Test]
    public void GetShareUri_ShouldGiveAFreeTurnLinkThatReadsBackWithoutTheCallLink()
    {
        var payload = Payload();
        payload["vk"] = "https://vk.com/call/join/private-call";
        var item = SvoRayFreeTurnFmt.Resolve(Encode(payload), out _)!;

        var shared = FmtHandler.GetShareUri(item);

        shared.Should().StartWith(SvoRayFreeTurnLink.Scheme);
        var again = SvoRayFreeTurnFmt.Resolve(shared!, out var msg);
        again.Should().NotBeNull(msg);
        again!.Password.Should().Be(item.Password);
        again.GetProtocolExtra().WgPublicKey.Should().Be("test-public-key");
        again.GetProtocolExtra().FreeTurnLink.Should().Be(item.GetProtocolExtra().FreeTurnLink);
        again.GetProtocolExtra().FreeTurnCallLink.Should().BeNull("the call link is private to whoever made the call");
    }

    [Test]
    public void BuildArguments_ShouldPassEveryValueAsOneFlagWithItsValue()
    {
        SvoRayFreeTurnLink.TryParse(Encode(Payload()), out var link, out _).Should().BeTrue();

        var args = link!.BuildArguments(41234, "https://vk.com/call/join/test-call");

        args.Should().Equal(
            "-listen=127.0.0.1:41234",
            "-peer=203.0.113.10:56000",
            "-provider=vk",
            "-mode=udp",
            "-links=https://vk.com/call/join/test-call",
            "-transport=tcp",
            "-n=1",
            "-obf-profile=rtpopus",
            $"-obf-key={ObfKey}",
            "-client-id=laptop-01",
            "-dns-mode=doh");
    }

    [Test]
    public void BuildArguments_DirectProvider_ShouldNotPassACallLink()
    {
        var payload = Payload();
        payload["provider"] = "direct";
        payload["dns"] = "plain";
        SvoRayFreeTurnLink.TryParse(Encode(payload), out var link, out _).Should().BeTrue();

        var args = link!.BuildArguments(41234, "https://vk.com/call/join/test-call");

        link.NeedsCallLink.Should().BeFalse();
        args.Should().NotContain(a => a.StartsWith("-links", StringComparison.Ordinal));
        args.Should().Contain("-dns-mode=plain");
        args.Should().NotContain(a => a.StartsWith("-routes", StringComparison.Ordinal));
    }

    [Test]
    [Arguments("https://vk.com/call/join/abc", true)]
    [Arguments("https://vk.ru/call/join/abc?x=1", true)]
    [Arguments("http://vk.com/call/join/abc", false)]
    [Arguments("https://vk.com/a,https://vk.com/b", false)]
    [Arguments("https://vk.com/call join", false)]
    [Arguments("vk.com/call/join/abc", false)]
    [Arguments("", false)]
    public void IsCallLink_ShouldAcceptOnlyOneHttpsAddress(string text, bool expected)
    {
        SvoRayFreeTurnLink.IsCallLink(text).Should().Be(expected);
    }

    private const string SessionFile = @"C:\placeholder\SvoRay\freeturn\vk_session.json";

    [Test]
    public void BuildArguments_VkCall_ShouldPointAtTheSessionFile()
    {
        SvoRayFreeTurnLink.TryParse(Encode(Payload()), out var link, out _).Should().BeTrue();

        var args = link!.BuildArguments(41234, "https://vk.com/call/join/test-call", SessionFile);

        link.NeedsVkSession("https://vk.com/call/join/test-call").Should().BeTrue();
        args.Should().Contain("-provider=vk").And.Contain($"-vk-cookies-file={SessionFile}");
        args.Should().HaveCount(12, "the eleven flags of a VK call and the session file, no more");
    }

    [Test]
    public void TryParse_LinkWithTheOldManualCaptcha_ShouldStillReadButNeverPassTheFlag()
    {
        // Links made for free-turn-proxy 4 may carry "mcap"; its client 5 refuses -manual-captcha.
        var payload = Payload();
        payload["mcap"] = true;
        SvoRayFreeTurnLink.TryParse(Encode(payload), out var link, out _).Should().BeTrue();

        link!.BuildArguments(41234, "https://vk.com/call/join/test-call", SessionFile)
            .Should().NotContain(a => a.Contains("captcha", StringComparison.OrdinalIgnoreCase));
        SvoRayFreeTurnLink.TryParse(link.ToLink(), out var again, out _).Should().BeTrue();
        again.Should().Be(link with { WireGuardConfig = null }, "the link SvoRay keeps (without the WireGuard config, kept apart) loses nothing but the dead flag");
        Encoding.UTF8.GetString(Convert.FromBase64String(Pad(link.ToLink()["freeturn://".Length..]))).Should().NotContain("mcap");
    }

    private static string Pad(string payload)
    {
        var text = payload.Replace('-', '+').Replace('_', '/');
        return text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '=');
    }

    [Test]
    public void BuildArguments_WorkspaceGuestLink_ShouldUseTheWorkspaceProviderWithoutASession()
    {
        var payload = Payload();
        payload["spc"] = 4;
        SvoRayFreeTurnLink.TryParse(Encode(payload), out var link, out _).Should().BeTrue();
        const string Guest = "https://calls.myteam.mail.ru/join/Guest-Code_1";

        var args = link!.BuildArguments(41234, Guest, SessionFile);

        link.NeedsVkSession(Guest).Should().BeFalse();
        args.Should().Contain(["-provider=workspace", $"-links={Guest}"]);
        args.Should().NotContain(a => a.StartsWith("-vk-cookies-file", StringComparison.Ordinal)
                                      || a.StartsWith("-streams-per-cred", StringComparison.Ordinal),
            "both are for VK calls only");
    }

    [Test]
    public void BuildArguments_DirectProvider_ShouldNeedNoSession()
    {
        var payload = Payload();
        payload["provider"] = "direct";
        SvoRayFreeTurnLink.TryParse(Encode(payload), out var link, out _).Should().BeTrue();

        link!.NeedsVkSession("https://vk.com/call/join/test-call").Should().BeFalse();
        link.BuildArguments(41234, null, SessionFile).Should().NotContain(a => a.StartsWith("-vk-cookies-file", StringComparison.Ordinal));
    }

    [Test]
    [Arguments("https://calls.myteam.mail.ru/join/AbC-12_x", true)]
    [Arguments("https://CALLS.MYTEAM.MAIL.RU/join/abc", true)]
    [Arguments("https://calls.myteam.mail.ru/join/abc?lang=ru", true)]
    [Arguments("https://calls.myteam.mail.ru/join/", false)]
    [Arguments("https://calls.myteam.mail.ru/join/a/b", false)]
    [Arguments("https://calls.myteam.mail.ru/call/abc", false)]
    [Arguments("https://calls.myteam.mail.ru:8443/join/abc", false)]
    [Arguments("https://user@calls.myteam.mail.ru/join/abc", false)]
    [Arguments("http://calls.myteam.mail.ru/join/abc", false)]
    [Arguments("https://calls.myteam.mail.ru.example.com/join/abc", false)]
    [Arguments("https://vk.com/call/join/abc", false)]
    [Arguments(null, false)]
    public void IsWorkspaceLink_ShouldMatchWhatTheClientTakesForAGuestLink(string? text, bool expected)
    {
        SvoRayFreeTurnLink.IsWorkspaceLink(text).Should().Be(expected);
    }

    [Test]
    public void NeedsVkSession_ShouldFollowTheCallLinkAsTypedOrSaved()
    {
        var item = SvoRayFreeTurnFmt.Resolve(Encode(Payload()), out _)!;

        SvoRayFreeTurnSettings.NeedsVkSession(item).Should().BeTrue("without a call link yet, a VK call is the usual one");
        SvoRayFreeTurnSettings.NeedsVkSession(item, "https://calls.myteam.mail.ru/join/abc").Should().BeFalse();
        item.SetProtocolExtra(item.GetProtocolExtra() with { FreeTurnCallLink = "https://calls.myteam.mail.ru/join/abc" });
        SvoRayFreeTurnSettings.NeedsVkSession(item).Should().BeFalse();
        SvoRayFreeTurnSettings.NeedsVkSession(item, "  ").Should().BeFalse("an empty field keeps the saved link");
        SvoRayFreeTurnSettings.NeedsVkSession(item, "https://vk.com/call/join/test-call").Should().BeTrue();
    }
}
