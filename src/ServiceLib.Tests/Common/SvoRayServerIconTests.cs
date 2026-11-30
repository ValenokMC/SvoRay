namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayServerIconTests
{
    private const string FreeTurnExtra = "{\"WgPublicKey\":\"key\",\"FreeTurnLink\":\"freeturn://example\"}";

    [Test]
    public void For_ImportedFreeTurnProfile_ShouldGetTheFreeTurnIcon()
    {
        // A profile exactly as a freeturn:// import stores it, with its extras serialised by SvoRay.
        var profile = SvoRayFreeTurnFmt.Resolve(
            ServiceLib.Tests.Fmt.SvoRayFreeTurnFmtTests.Encode(ServiceLib.Tests.Fmt.SvoRayFreeTurnFmtTests.Payload()), out _)!;

        SvoRayServerIcon.For(profile.ConfigType, profile.ProtoExtra, null).Should().Be(ESvoRayServerIcon.FreeTurn);
        SvoRayServerIcon.For(EConfigType.WireGuard, "{\"FreeTurnLink\":\"\"}", null).Should().Be(ESvoRayServerIcon.WireGuard);
        SvoRayServerIcon.For(EConfigType.WireGuard, "not json", null).Should().Be(ESvoRayServerIcon.WireGuard);
    }

    [Test]
    public void For_FlagWinsOverEveryType()
    {
        SvoRayServerIcon.For(EConfigType.WireGuard, FreeTurnExtra, "de").Should().Be(ESvoRayServerIcon.None);
        SvoRayServerIcon.For(EConfigType.VLESS, null, "fi").Should().Be(ESvoRayServerIcon.None);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("{\"WgPublicKey\":\"key\"}")]
    [Arguments("{\"FreeTurnLink\":\"\"}")]
    [Arguments("{\"FreeTurnLink\":null}")]
    [Arguments("not json with FreeTurnLink")]
    public void For_WireGuardWithoutLinkIsWireGuard(string? extra)
    {
        SvoRayServerIcon.For(EConfigType.WireGuard, extra, null).Should().Be(ESvoRayServerIcon.WireGuard);
    }

    [Test]
    public void For_WireGuardWithFreeTurnLinkIsFreeTurn()
    {
        SvoRayServerIcon.For(EConfigType.WireGuard, FreeTurnExtra, null).Should().Be(ESvoRayServerIcon.FreeTurn);
    }

    [Test]
    public void For_OtherTypesWithoutFlagAreServers()
    {
        // A FreeTurn link means nothing on a type other than WireGuard.
        SvoRayServerIcon.For(EConfigType.VLESS, FreeTurnExtra, null).Should().Be(ESvoRayServerIcon.Server);
        SvoRayServerIcon.For(EConfigType.Shadowsocks, null, null).Should().Be(ESvoRayServerIcon.Server);
        SvoRayServerIcon.For(EConfigType.PolicyGroup, null, null).Should().Be(ESvoRayServerIcon.Server);
    }

    [Test]
    public void For_ModelReadsTheFlagFromTheName()
    {
        var flagged = new ProfileItemModel { ConfigType = EConfigType.WireGuard, Remarks = "\U0001F1E9\U0001F1EA Germany" };
        var warp = new ProfileItemModel { ConfigType = EConfigType.WireGuard, Remarks = "Cloudflare WARP" };

        SvoRayServerIcon.For(flagged).Should().Be(ESvoRayServerIcon.None);
        SvoRayServerIcon.For(warp).Should().Be(ESvoRayServerIcon.WireGuard);
    }

    [Test]
    public void ServerList_CarriesTheIcon()
    {
        var profiles = new List<ProfileItemModel>
        {
            new() { IndexId = "de", ConfigType = EConfigType.VLESS, Remarks = "\U0001F1E9\U0001F1EA Germany", Subid = "a" },
            new() { IndexId = "warp", ConfigType = EConfigType.WireGuard, Remarks = "Cloudflare WARP" },
            new() { IndexId = "ft", ConfigType = EConfigType.WireGuard, Remarks = "FreeTurn", ProtoExtra = FreeTurnExtra },
            new() { IndexId = "own", ConfigType = EConfigType.Trojan, Remarks = "Home server" },
        };
        var subs = new List<SubItem> { new() { Id = "a", Remarks = "MyVPN", Url = "https://example.com/sub" } };

        var (servers, _) = SvoRayServerList.Build(profiles, subs, "Standalone", "Add");

        servers.Select(t => (t.ID, t.Icon)).Should().Equal(
            ("de", ESvoRayServerIcon.None),
            ("warp", ESvoRayServerIcon.WireGuard),
            ("ft", ESvoRayServerIcon.FreeTurn),
            ("own", ESvoRayServerIcon.Server));
    }
}
