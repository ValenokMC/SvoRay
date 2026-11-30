namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

[NotInParallel(nameof(SvoRayServerRowsTests))]
public class SvoRayServerRowsTests
{
    private const string All = "All";
    private const string Standalone = "Servers added on their own";

    private static ProfileItemModel Profile(EConfigType type = EConfigType.VLESS, string subId = "", string network = "raw", string security = "") => new()
    {
        IndexId = "id",
        ConfigType = type,
        Remarks = "Server",
        Address = "198.51.100.1",
        Port = 443,
        Network = network,
        StreamSecurity = security,
        Subid = subId,
    };

    [Test]
    public void ManualProtocols_ShouldOfferEveryProtocolOnceAndEditThemInThePanel()
    {
        var protocols = Enum.GetValues<EConfigType>().Where(type => !type.IsComplexType()).ToList();

        SvoRayServerRows.ManualProtocols.Should().OnlyHaveUniqueItems();
        SvoRayServerRows.ManualProtocols.Should().BeEquivalentTo(protocols, "every protocol of v2rayN's Add menu stays reachable");
        SvoRayServerRows.ManualProtocols.Should().HaveCount(12);
        SvoRayServerRows.ManualProtocols.Select(SvoRayServerRows.EditorFor).Should().AllBeEquivalentTo(ESvoRayServerEditor.Standard);
    }

    [Test]
    public void ExpertKinds_ShouldBeTheComplexKindsWithTheirEditors()
    {
        SvoRayServerRows.ExpertKinds.Should().BeEquivalentTo(Enum.GetValues<EConfigType>().Where(type => type.IsComplexType()));
        SvoRayServerRows.EditorFor(EConfigType.Custom).Should().Be(ESvoRayServerEditor.Custom);
        SvoRayServerRows.EditorFor(EConfigType.Outbound).Should().Be(ESvoRayServerEditor.Custom);
        SvoRayServerRows.EditorFor(EConfigType.PolicyGroup).Should().Be(ESvoRayServerEditor.Group);
        SvoRayServerRows.EditorFor(EConfigType.ProxyChain).Should().Be(ESvoRayServerEditor.Group);
    }

    [Test]
    public void SortColumns_ShouldOfferEverySortableColumnOfTheOldTable()
    {
        var all = SvoRayServerRows.SortColumns(statistics: true, ipInfo: true).Select(column => column.Column).ToList();

        all.Should().OnlyHaveUniqueItems();
        all.Should().BeEquivalentTo(Enum.GetValues<EServerColName>().Where(column => column != EServerColName.Def),
            "every column v2rayN's table could be sorted by stays sortable");

        var plain = SvoRayServerRows.SortColumns(statistics: false, ipInfo: false).Select(column => column.Column).ToList();
        plain.Should().NotContain([EServerColName.IpInfo, EServerColName.TodayUp, EServerColName.TotalDown]);
        plain.First().Should().Be(EServerColName.Remarks);
    }

    [Test]
    public void ProtocolName_ShouldSpellTheProtocolsAsPeopleDo()
    {
        SvoRayServerRows.ProtocolName(EConfigType.Anytls).Should().Be("AnyTLS");
        SvoRayServerRows.ProtocolName(EConfigType.Naive).Should().Be("NaïveProxy");
        SvoRayServerRows.ProtocolName(EConfigType.VLESS).Should().Be("VLESS");
        SvoRayServerRows.ProtocolName(EConfigType.PolicyGroup).Should().Be(ResUI.TbConfigTypePolicyGroup);
    }

    [Test]
    public void Chips_ShouldStartWithAllThenTheSubscriptionsThenTheStandaloneServers()
    {
        var subs = new List<SubItem>
        {
            new() { Remarks = ResUI.AllGroupServers },
            new() { Id = "a", Remarks = "\U0001F1E9\U0001F1EA Germany VPN", Url = "https://a.example/sub" },
            new() { Id = "b", Remarks = "import_sub", Url = "https://cdn.example.com/private/token" },
        };

        var chips = SvoRayServerRows.Chips(subs, hasStandalone: true, All, Standalone);

        chips.Select(chip => (chip.Kind, chip.SubId, chip.Title, chip.FlagCode)).Should().Equal(
            (ESvoRayServerChipKind.All, null, All, null),
            (ESvoRayServerChipKind.Subscription, "a", "Germany VPN", "de"),
            (ESvoRayServerChipKind.Subscription, "b", "cdn.example.com", null),
            (ESvoRayServerChipKind.Standalone, null, Standalone, null));

        SvoRayServerRows.Chips(subs, hasStandalone: false, All, Standalone)
            .Should().NotContain(chip => chip.Kind == ESvoRayServerChipKind.Standalone);
    }

    [Test]
    public void SubIndexIdFor_ShouldNarrowOnlyToASubscription()
    {
        SvoRayServerRows.SubIndexIdFor(new(ESvoRayServerChipKind.Subscription, "a", "A", null)).Should().Be("a");
        SvoRayServerRows.SubIndexIdFor(new(ESvoRayServerChipKind.All, null, All, null)).Should().BeEmpty();
        SvoRayServerRows.SubIndexIdFor(new(ESvoRayServerChipKind.Standalone, null, Standalone, null)).Should().BeEmpty();
    }

    [Test]
    public void IsStandalone_ShouldMeanNoSubscriptionOrOneThatIsGone()
    {
        var subIds = new HashSet<string> { "a" };

        SvoRayServerRows.IsStandalone(Profile(subId: ""), subIds).Should().BeTrue();
        SvoRayServerRows.IsStandalone(Profile(subId: "deleted"), subIds).Should().BeTrue();
        SvoRayServerRows.IsStandalone(Profile(subId: "a"), subIds).Should().BeFalse();
    }

    [Test]
    public void Delay_ShouldReadAsSpeedOrFailureOrTheTestsNote()
    {
        const string ms = "{0} ms";
        const string failed = "no answer";

        SvoRayServerRows.Delay(149, "149", ms, failed).Should().Be((ESvoRayDelayLevel.Fast, "149 ms"));
        SvoRayServerRows.Delay(150, "150", ms, failed).Level.Should().Be(ESvoRayDelayLevel.Usable);
        SvoRayServerRows.Delay(399, "399", ms, failed).Level.Should().Be(ESvoRayDelayLevel.Usable);
        SvoRayServerRows.Delay(400, "400", ms, failed).Level.Should().Be(ESvoRayDelayLevel.Slow);
        SvoRayServerRows.Delay(-1, "-1", ms, failed).Should().Be((ESvoRayDelayLevel.Failed, failed));
        SvoRayServerRows.Delay(0, "-1", ms, failed).Level.Should().Be(ESvoRayDelayLevel.Failed, "a fresh result arrives as text first");
        SvoRayServerRows.Delay(0, "Testing...", ms, failed).Should().Be((ESvoRayDelayLevel.Message, "Testing..."));
        SvoRayServerRows.Delay(0, "", ms, failed).Should().Be((ESvoRayDelayLevel.None, ""));
        SvoRayServerRows.Delay(0, null, ms, failed).Level.Should().Be(ESvoRayDelayLevel.None);
        SvoRayServerRows.Delay(0, "0", ms, failed).Level.Should().Be(ESvoRayDelayLevel.None);
    }

    [Test]
    public void Speed_ShouldAddTheUnitToNumbersOnly()
    {
        var expected = string.Format("{0} MB/s", 12.5m.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture));

        SvoRayServerRows.Speed("12.5", "{0} MB/s").Should().Be(expected);
        SvoRayServerRows.Speed(" 12.50 ", "{0} MB/s").Should().Be(expected);
        SvoRayServerRows.Speed("Timeout", "{0} MB/s").Should().Be("Timeout");
        SvoRayServerRows.Speed("", "{0} MB/s").Should().BeEmpty();
        SvoRayServerRows.Speed(null, "{0} MB/s").Should().BeEmpty();
    }

    [Test]
    public void Subtitle_ShouldNameProtocolTransportSecurityAndSourceButNeverTheAddress()
    {
        SvoRayServerRows.Subtitle(Profile(network: "ws", security: "reality"), "MyVPN").Should().Be("VLESS · ws · Reality · MyVPN");
        SvoRayServerRows.Subtitle(Profile(EConfigType.Trojan, network: "raw", security: "tls"), null).Should().Be("Trojan · TLS");
        SvoRayServerRows.Subtitle(Profile(EConfigType.Shadowsocks, network: ""), null).Should().Be("Shadowsocks");
        SvoRayServerRows.Subtitle(Profile(EConfigType.PolicyGroup, network: "ws", security: "tls"), null)
            .Should().Be(ResUI.TbConfigTypePolicyGroup, "a group has no transport of its own");

        SvoRayServerRows.Subtitle(Profile(network: "ws", security: "tls"), "MyVPN").Should().NotContain("198.51.100.1");
    }

    [Test]
    public void NameOf_ShouldTakeTheFlagOutOfTheName()
    {
        var profile = Profile();
        profile.Remarks = "\U0001F1EB\U0001F1EE Finland 1";

        SvoRayServerRows.NameOf(profile).Should().Be(("fi", "Finland 1"));

        profile.Remarks = "";
        SvoRayServerRows.NameOf(profile).Should().Be((null, "[VLESS]"), "a server without a name shows its protocol, never its address");
    }

    [Test]
    public void Details_ShouldShowTheOldColumnsWithTrafficAndIpOnlyWhenEnabled()
    {
        var profile = Profile(network: "ws", security: "tls");
        profile.TodayUp = "1 MB";
        profile.TodayDown = "2 MB";
        profile.TotalUp = "3 MB";
        profile.TotalDown = "4 MB";
        profile.IpInfo = "NL";

        var basic = SvoRayServerRows.Details(profile, "MyVPN", statistics: false, ipInfo: false);
        basic.Should().Equal(
            (ResUI.SvoRayServerProtocol, "VLESS"),
            (ResUI.LvAddress, "198.51.100.1"),
            (ResUI.LvPort, "443"),
            (ResUI.GbTransport, "ws"),
            (ResUI.LvTLS, "tls"),
            (ResUI.SvoRayServerSource, "MyVPN"));

        var full = SvoRayServerRows.Details(profile, null, statistics: true, ipInfo: true);
        full.Should().Contain((ResUI.SvoRayServerSource, ResUI.SvoRayStandaloneServers));
        full.Should().Contain((ResUI.LvTestIpInfo, "NL"));
        full.Should().Contain((ResUI.LvTotalDownloadDataAmount, "4 MB"));
        full.Should().HaveCount(basic.Count + 5);
    }

    [Test]
    public void Details_ShouldLeaveOutEmptyValuesAndTheAddressOfAGroup()
    {
        var plain = Profile(network: "raw", security: "");
        SvoRayServerRows.Details(plain, null, statistics: true, ipInfo: true)
            .Select(row => row.Label).Should().NotContain([ResUI.LvTLS, ResUI.LvTestIpInfo, ResUI.LvTodayUploadDataAmount]);

        var group = Profile(EConfigType.PolicyGroup);
        SvoRayServerRows.Details(group, null, statistics: false, ipInfo: false)
            .Select(row => row.Label).Should().Equal(ResUI.SvoRayServerProtocol, ResUI.SvoRayServerSource);
    }

    [Test]
    public void IsFailureNotice_ShouldTellFailuresFromOtherNotices()
    {
        SvoRayServerRows.IsFailureNotice(ResUI.OperationFailed).Should().BeTrue();
        SvoRayServerRows.IsFailureNotice(ResUI.FillServerAddress).Should().BeTrue();
        SvoRayServerRows.IsFailureNotice(ResUI.NoValidQRcodeFound).Should().BeTrue();
        SvoRayServerRows.IsFailureNotice(ResUI.OperationSuccess).Should().BeFalse();
        SvoRayServerRows.IsFailureNotice(ResUI.SpeedtestingPressEscToExit).Should().BeFalse();
        SvoRayServerRows.IsFailureNotice(null).Should().BeFalse();
    }
}
