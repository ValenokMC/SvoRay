namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

[NotInParallel(nameof(SvoRayServerListTests))]
public class SvoRayServerListTests
{
    private const string Standalone = "Servers added on their own";
    private const string Add = "Add a subscription or file…";

    private static ProfileItemModel Profile(string indexId, string remarks, string subId = "") => new()
    {
        IndexId = indexId,
        Remarks = remarks,
        Address = "198.51.100.1",
        Port = 443,
        Subid = subId,
    };

    private static SubItem Sub(string id, string remarks, string url = "https://example.com/sub") => new()
    {
        Id = id,
        Remarks = remarks,
        Url = url,
    };

    [Test]
    public void Build_ShouldGroupServersUnderTheirSourceAndEndWithAdd()
    {
        var profiles = new List<ProfileItemModel>
        {
            Profile("warp", "Cloudflare WARP"),
            Profile("nl", "Netherlands", "sub-a"),
            Profile("de", "Germany", "sub-b"),
            Profile("fi", "Finland", "sub-a"),
        };
        var subs = new List<SubItem> { Sub("sub-a", "MyVPN"), Sub("sub-b", "Backup") };

        var (servers, grouped) = SvoRayServerList.Build(profiles, subs, Standalone, Add);

        grouped.Select(t => (t.Kind, t.ListText)).Should().Equal(
            (ESimpleServerItemKind.Subscription, "MyVPN · 2"),
            (ESimpleServerItemKind.Server, "Netherlands"),
            (ESimpleServerItemKind.Server, "Finland"),
            (ESimpleServerItemKind.Subscription, "Backup · 1"),
            (ESimpleServerItemKind.Server, "Germany"),
            (ESimpleServerItemKind.Standalone, Standalone),
            (ESimpleServerItemKind.Server, "Cloudflare WARP"),
            (ESimpleServerItemKind.Add, Add));

        servers.Select(t => t.ID).Should().Equal("nl", "fi", "de", "warp");
        grouped.Where(t => t.IsServer).Should().Equal(servers, "both selectors must share the selected object");
    }

    [Test]
    public void Build_ClosedSelectorShouldNameTheSourceOnlyWithSeveralSources()
    {
        var subs = new List<SubItem> { Sub("sub-a", "MyVPN") };

        var (single, _) = SvoRayServerList.Build([Profile("nl", "Netherlands", "sub-a")], subs, Standalone, Add);
        single[0].Text.Should().Be("Netherlands");

        var (several, _) = SvoRayServerList.Build(
            [Profile("nl", "Netherlands", "sub-a"), Profile("warp", "Cloudflare WARP")], subs, Standalone, Add);
        several[0].Text.Should().Be("MyVPN · Netherlands");
        several[1].Text.Should().Be("Cloudflare WARP");
    }

    [Test]
    public void Build_OnlyHeadingsOfSubscriptionsAndStandaloneServersCanBeRemoved()
    {
        var (_, grouped) = SvoRayServerList.Build(
            [Profile("nl", "Netherlands", "sub-a"), Profile("warp", "Cloudflare WARP"), Profile("lost", "Orphan", "deleted-sub")],
            [Sub("sub-a", "MyVPN")], Standalone, Add);

        grouped.Where(t => t.CanRemove).Select(t => t.ListText)
            .Should().Equal("MyVPN · 1", "Cloudflare WARP", "Orphan");
        grouped.Single(t => t.Kind == ESimpleServerItemKind.Subscription).SubId.Should().Be("sub-a");
        grouped.Where(t => !t.IsServer).Should().OnlyContain(t => t.ID == null, "nothing but a server may be selected");
    }

    [Test]
    public void Build_EmptySubscriptionWithLinkStaysRemovable()
    {
        var (_, grouped) = SvoRayServerList.Build([],
            [Sub("broken", "Broken"), Sub("local", "Local", url: "")], Standalone, Add);

        grouped.Select(t => (t.Kind, t.ListText)).Should().Equal(
            (ESimpleServerItemKind.Subscription, "Broken · 0"),
            (ESimpleServerItemKind.Add, Add));
    }

    [Test]
    public void Build_WithAnAutoTitleShouldPutAnAutoRowFirstUnderASubscriptionWithSeveralServers()
    {
        var profiles = new List<ProfileItemModel>
        {
            Profile("warp", "Cloudflare WARP"),
            Profile("nl", "Netherlands", "sub-a"),
            Profile("de", "Germany", "sub-b"),
            Profile("fi", "Finland", "sub-a"),
        };
        var subs = new List<SubItem> { Sub("sub-a", "MyVPN"), Sub("sub-b", "Backup") };

        var (servers, grouped) = SvoRayServerList.Build(profiles, subs, Standalone, Add, "Auto (fastest)");

        grouped.Select(t => (t.Kind, t.ListText)).Should().Equal(
            (ESimpleServerItemKind.Subscription, "MyVPN · 2"),
            (ESimpleServerItemKind.Auto, "Auto (fastest)"),
            (ESimpleServerItemKind.Server, "Netherlands"),
            (ESimpleServerItemKind.Server, "Finland"),
            (ESimpleServerItemKind.Subscription, "Backup · 1"),
            (ESimpleServerItemKind.Server, "Germany"),
            (ESimpleServerItemKind.Standalone, Standalone),
            (ESimpleServerItemKind.Server, "Cloudflare WARP"),
            (ESimpleServerItemKind.Add, Add));
        servers.Select(t => t.ID).Should().Equal(SvoRayAutoServer.RowId("sub-a"), "nl", "fi", "de", "warp");
        grouped.Where(t => t.IsServer).Should().Equal(servers, "both selectors must share the selected object");

        var auto = servers[0];
        auto.ShortText.Should().Be("MyVPN · Auto (fastest)", "the closed selector names the subscription");
        auto.SubId.Should().Be("sub-a");
        auto.Icon.Should().Be(ESvoRayServerIcon.Auto);
        auto.CanRemove.Should().BeFalse();
    }

    [Test]
    public void Build_ShouldNotCountServersThatCannotTakeTurnsForTheAutoRow()
    {
        var wireGuard = Profile("wg", "WireGuard", "sub-a");
        wireGuard.ConfigType = EConfigType.WireGuard;
        var profiles = new List<ProfileItemModel> { Profile("nl", "Netherlands", "sub-a"), wireGuard };

        var (servers, _) = SvoRayServerList.Build(profiles, [Sub("sub-a", "MyVPN")], Standalone, Add, "Auto (fastest)");

        servers.Should().NotContain(t => t.IsAuto);
    }

    [Test]
    public void Build_WithoutAnAutoTitleShouldAddNoAutoRow()
    {
        var profiles = new List<ProfileItemModel> { Profile("nl", "Netherlands", "sub-a"), Profile("fi", "Finland", "sub-a") };

        var (servers, grouped) = SvoRayServerList.Build(profiles, [Sub("sub-a", "MyVPN")], Standalone, Add);

        servers.Concat(grouped).Should().NotContain(t => t.IsAuto);
    }
}

[NotInParallel(nameof(SvoRayFlagTests))]
public class SvoRayFlagTests
{
    [Test]
    [Arguments("\U0001F1E9\U0001F1EA Germany", "de", "Germany")]
    [Arguments("Finland \U0001F1EB\U0001F1EE", "fi", "Finland")]
    [Arguments("Provider · \U0001F1EC\U0001F1EA Tbilisi", "ge", "Provider ·  Tbilisi")]
    [Arguments("Netherlands", null, "Netherlands")]
    [Arguments("", null, "")]
    public void Split_takes_the_flag_out_of_the_name(string name, string? code, string text)
    {
        SvoRayFlag.Split(name).Should().Be((code, text));
    }
}
