namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>The non-UI rules behind the Subscriptions page: its cards, intervals, link check, server picker and field coverage.</summary>
[NotInParallel(nameof(SvoRaySubscriptionPageTests))]
public class SvoRaySubscriptionPageTests
{
    private const long Gb = 1L << 30;
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static SubItem Sub(string? usage = null, long lastSuccess = 0, bool enabled = true, int interval = 360, string url = "https://example.com/sub") => new()
    {
        Id = "sub1",
        Remarks = "Provider",
        Url = url,
        UsageInfo = usage,
        LastSuccessTime = lastSuccess,
        Enabled = enabled,
        AutoUpdateInterval = interval,
    };

    #region Card

    [Test]
    public void Card_ShouldShowWhatIsLeftOfTheQuota()
    {
        var card = SvoRaySubscriptionCard.For(Sub($"upload={10 * Gb}; download={30 * Gb}; total={100 * Gb}; expire=0"), 12, Now);

        card.Title.Should().Be("Provider");
        card.ServerCount.Should().Be(12);
        card.RemainingBytes.Should().Be(60 * Gb);
        card.IsLowOnTraffic.Should().BeFalse();
        card.ExpiresAt.Should().BeNull();
        card.DaysLeft.Should().BeNull();
        card.IsExpired.Should().BeFalse();
    }

    [Test]
    public void Card_ShouldWarnAtTheHomeScreensThreshold()
    {
        SvoRaySubscriptionCard.For(Sub($"upload=0; download={90 * Gb}; total={100 * Gb}"), 1, Now).IsLowOnTraffic.Should().BeTrue();
        SvoRaySubscriptionCard.For(Sub($"upload=0; download={89 * Gb}; total={100 * Gb}"), 1, Now).IsLowOnTraffic.Should().BeFalse();
    }

    [Test]
    public void Card_ShouldNeverShowANegativeRemainder()
    {
        var card = SvoRaySubscriptionCard.For(Sub($"upload=0; download={120 * Gb}; total={100 * Gb}"), 1, Now);

        card.RemainingBytes.Should().Be(0);
        card.IsLowOnTraffic.Should().BeTrue();
    }

    [Test]
    public void Card_WithoutALimit_ShouldHaveUsageButNoRemainder()
    {
        var card = SvoRaySubscriptionCard.For(Sub($"upload=1; download={5 * Gb}"), 1, Now);

        card.Usage.Should().NotBeNull();
        card.RemainingBytes.Should().BeNull();
        card.IsLowOnTraffic.Should().BeFalse();
    }

    [Test]
    public void Card_WithoutTheHeader_ShouldShowNoUsage()
    {
        var card = SvoRaySubscriptionCard.For(Sub(), 0, Now);

        card.Usage.Should().BeNull();
        card.RemainingBytes.Should().BeNull();
        card.ExpiresAt.Should().BeNull();
    }

    [Test]
    public void Card_ShouldCountTheDaysLeftUpToTheExpiry()
    {
        var expire = Now.AddDays(10).AddHours(-3).ToUnixTimeSeconds();
        var card = SvoRaySubscriptionCard.For(Sub($"upload=0; download=0; total=1; expire={expire}"), 1, Now);

        card.ExpiresAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(expire));
        card.DaysLeft.Should().Be(10);
        card.IsExpired.Should().BeFalse();
        card.ExpiresSoon.Should().BeFalse();
    }

    [Test]
    [Arguments(1)]
    [Arguments(3 * 24)]
    public void Card_ShouldMarkAnExpiryInAFewDaysAsSoon(int hours)
    {
        var expire = Now.AddHours(hours).ToUnixTimeSeconds();
        var card = SvoRaySubscriptionCard.For(Sub($"total=1; expire={expire}"), 1, Now);

        card.ExpiresSoon.Should().BeTrue();
        card.IsExpired.Should().BeFalse();
        card.DaysLeft.Should().BeGreaterThan(0);
    }

    [Test]
    [Arguments(0)]
    [Arguments(-86400)]
    public void Card_ShouldMarkAPassedExpiry(int secondsFromNow)
    {
        var expire = Now.AddSeconds(secondsFromNow).ToUnixTimeSeconds();
        var card = SvoRaySubscriptionCard.For(Sub($"total=1; expire={expire}"), 1, Now);

        card.IsExpired.Should().BeTrue();
        card.ExpiresSoon.Should().BeFalse();
        card.DaysLeft.Should().Be(0);
    }

    [Test]
    public void Card_ShouldIgnoreAnExpiryNoDateCanHold()
    {
        var card = SvoRaySubscriptionCard.For(Sub($"total=1; expire={long.MaxValue}"), 1, Now);

        card.ExpiresAt.Should().BeNull();
        card.DaysLeft.Should().BeNull();
    }

    [Test]
    public void Card_ShouldShowTheLastDownloadThatBroughtServers()
    {
        var updated = Now.AddHours(-2).ToUnixTimeSeconds();

        SvoRaySubscriptionCard.For(Sub(lastSuccess: updated), 1, Now).LastUpdated.Should().Be(DateTimeOffset.FromUnixTimeSeconds(updated));
        SvoRaySubscriptionCard.For(Sub(lastSuccess: 0), 1, Now).LastUpdated.Should().BeNull();
    }

    [Test]
    public void Card_ShouldNotShowTheSchedulersTime()
    {
        // The scheduler sets UpdateTime back after a failed attempt: it is no "updated at".
        var sub = Sub(lastSuccess: 0);
        sub.UpdateTime = Now.AddMinutes(-330).ToUnixTimeSeconds();

        SvoRaySubscriptionCard.For(sub, 1, Now).LastUpdated.Should().BeNull();
    }

    [Test]
    public void Card_ShouldSayHowTheSubscriptionRefreshes()
    {
        SvoRaySubscriptionCard.For(Sub(interval: 360), 1, Now).Update.Should().Be(ESvoRaySubscriptionUpdate.Automatic);
        SvoRaySubscriptionCard.For(Sub(interval: 360), 1, Now).IntervalMinutes.Should().Be(360);
        SvoRaySubscriptionCard.For(Sub(interval: 0), 1, Now).Update.Should().Be(ESvoRaySubscriptionUpdate.Manual);
        // "Enable update" off wins: UpdateProcess skips it even when asked by hand.
        SvoRaySubscriptionCard.For(Sub(enabled: false, interval: 360), 1, Now).Update.Should().Be(ESvoRaySubscriptionUpdate.Off);
    }

    [Test]
    [Arguments("")]
    [Arguments(null)]
    [Arguments("ftp://example.com/list")]
    public void Card_GroupWithoutALink_ShouldHaveNothingToUpdate(string? url)
    {
        var card = SvoRaySubscriptionCard.For(Sub(url: url!), 3, Now);

        card.Update.Should().Be(ESvoRaySubscriptionUpdate.NoLink);
        card.CanUpdate.Should().BeFalse();
    }

    [Test]
    public void Card_ShouldOnlyOfferUpdateWhereUpdateProcessDownloads()
    {
        SvoRaySubscriptionCard.For(Sub(interval: 360), 1, Now).CanUpdate.Should().BeTrue();
        SvoRaySubscriptionCard.For(Sub(interval: 0), 1, Now).CanUpdate.Should().BeTrue();
        SvoRaySubscriptionCard.For(Sub(enabled: false), 1, Now).CanUpdate.Should().BeFalse();
        SvoRaySubscriptionCard.For(Sub(url: "http://192.168.1.10/sub"), 1, Now).CanUpdate.Should().BeTrue();
    }

    [Test]
    public void Card_ShouldUseTheHomeScreensName()
    {
        var sub = Sub();
        sub.Remarks = "import_sub";
        sub.ProfileTitle = "Panel title";

        SvoRaySubscriptionCard.For(sub, 1, Now).Title.Should().Be(SvoRaySubscriptionLabel.For(sub)).And.Be("Panel title");
    }

    #endregion Card

    #region Interval

    [Test]
    public void Interval_ShouldOfferTheDefaultAmongThePresets()
    {
        SvoRaySubscriptionInterval.Presets.Should().Contain(SvoRayAutoUpdate.SubscriptionIntervalMinutes);
        SvoRaySubscriptionInterval.Presets.Should().BeInAscendingOrder();
        SvoRaySubscriptionInterval.Choices(360).Should().Equal(SvoRaySubscriptionInterval.Presets);
        SvoRaySubscriptionInterval.Choices(0).Should().Equal(SvoRaySubscriptionInterval.Presets);
    }

    [Test]
    public void Interval_ShouldKeepAValueThatIsNoPreset()
    {
        var choices = SvoRaySubscriptionInterval.Choices(45);

        choices.Should().Contain(45);
        choices.Should().BeInAscendingOrder();
        choices.Should().HaveCount(SvoRaySubscriptionInterval.Presets.Count + 1);
    }

    [Test]
    public void Interval_TurnedOn_ShouldKeepThePreviousValueOrUseTheDefault()
    {
        SvoRaySubscriptionInterval.WhenTurnedOn(90).Should().Be(90);
        SvoRaySubscriptionInterval.WhenTurnedOn(0).Should().Be(SvoRayAutoUpdate.SubscriptionIntervalMinutes);
        SvoRaySubscriptionInterval.WhenTurnedOn(-5).Should().Be(SvoRayAutoUpdate.SubscriptionIntervalMinutes);
    }

    [Test]
    public void Interval_ShouldTellWholeHours()
    {
        SvoRaySubscriptionInterval.IsWholeHours(120).Should().BeTrue();
        SvoRaySubscriptionInterval.IsWholeHours(90).Should().BeFalse();
        SvoRaySubscriptionInterval.IsWholeHours(0).Should().BeFalse();
    }

    #endregion Interval

    #region Link

    [Test]
    [Arguments(null, ESvoRaySubscriptionLinkCheck.Empty)]
    [Arguments("   ", ESvoRaySubscriptionLinkCheck.Empty)]
    [Arguments("vless://00000000-0000-0000-0000-000000000000@198.51.100.1:443", ESvoRaySubscriptionLinkCheck.NotALink)]
    [Arguments("just some text", ESvoRaySubscriptionLinkCheck.NotALink)]
    [Arguments("http://example.com/sub", ESvoRaySubscriptionLinkCheck.Insecure)]
    [Arguments("http://192.168.1.10:8080/sub", ESvoRaySubscriptionLinkCheck.Ok)]
    [Arguments("https://example.com/sub?token=x", ESvoRaySubscriptionLinkCheck.Ok)]
    [Arguments("  https://example.com/sub  ", ESvoRaySubscriptionLinkCheck.Ok)]
    public void Link_ShouldBeCheckedAsTheImportChecksIt(string? value, ESvoRaySubscriptionLinkCheck expected)
    {
        SvoRaySubscriptionLink.Check(value).Should().Be(expected);
    }

    #endregion Link

    #region Server picker

    private static ProfileItem Profile(string remarks, EConfigType type = EConfigType.VLESS) => new()
    {
        Remarks = remarks,
        ConfigType = type,
    };

    [Test]
    public void ProfileSearch_ShouldMatchAnyCaseAndLeaveOutCustomConfigs()
    {
        List<ProfileItem> profiles = [Profile("Finland 1"), Profile("finland 2"), Profile("Germany"), Profile("Finland custom", EConfigType.Custom)];

        SvoRayProfileSearch.Remarks(profiles, "FIN").Should().Equal("Finland 1", "finland 2");
        SvoRayProfileSearch.Remarks(profiles, null).Should().Equal("Finland 1", "finland 2", "Germany");
    }

    [Test]
    public void ProfileSearch_ShouldListEachNameOnceAndSkipNamelessServers()
    {
        List<ProfileItem> profiles = [Profile("Same"), Profile("Same"), Profile("")];

        SvoRayProfileSearch.Remarks(profiles, " ").Should().Equal("Same");
    }

    [Test]
    public void ProfileSearch_ShouldStopAtTheLimit()
    {
        var profiles = Enumerable.Range(0, SvoRayProfileSearch.MaxResults + 20).Select(i => Profile($"Server {i}")).ToList();

        SvoRayProfileSearch.Remarks(profiles, "server").Should().HaveCount(SvoRayProfileSearch.MaxResults);
    }

    #endregion Server picker

    #region Add

    [Test]
    [Arguments(false, true, 0L, 100L, ESvoRaySubscriptionAddResult.Added)]
    [Arguments(false, false, 0L, 0L, ESvoRaySubscriptionAddResult.NoServers)]
    [Arguments(true, true, 50L, 100L, ESvoRaySubscriptionAddResult.Refreshed)]
    // The import says "success" for a link already there whose download failed: it still has servers.
    [Arguments(true, true, 50L, 50L, ESvoRaySubscriptionAddResult.AlreadyThere)]
    [Arguments(true, false, 50L, 50L, ESvoRaySubscriptionAddResult.NoServers)]
    public void Add_ShouldTellWhatHappened(bool existed, bool imported, long before, long after, ESvoRaySubscriptionAddResult expected)
    {
        SvoRaySubscriptionAdd.Outcome(existed, imported, before, after).Should().Be(expected);
    }

    [Test]
    public void Add_OnlyADownloadThatWorked_ShouldCountAsARefresh()
    {
        SvoRaySubscriptionAdd.CountsAsRefresh(ESvoRaySubscriptionAddResult.Added).Should().BeTrue();
        SvoRaySubscriptionAdd.CountsAsRefresh(ESvoRaySubscriptionAddResult.Refreshed).Should().BeTrue();
        SvoRaySubscriptionAdd.CountsAsRefresh(ESvoRaySubscriptionAddResult.AlreadyThere).Should().BeFalse();
        SvoRaySubscriptionAdd.CountsAsRefresh(ESvoRaySubscriptionAddResult.NoServers).Should().BeFalse();
    }

    [Test]
    public void AddOptions_ShouldSetWhatWasFilledIn()
    {
        var sub = new SubItem { UserAgent = "", ConvertTarget = null };

        new SvoRaySubscriptionOptions(" Happ/1.0 ", " {\"X-hwid\": \"1\"} ", "clash", " ^(DE|NL) ").ApplyTo(sub);

        sub.UserAgent.Should().Be("Happ/1.0");
        sub.RequestHeaders.Should().Be("{\"X-hwid\": \"1\"}");
        sub.ConvertTarget.Should().Be("clash");
        sub.Filter.Should().Be(" ^(DE|NL) ", "a space can be part of a regular expression");
    }

    [Test]
    public void AddOptions_ShouldLeaveEmptyOnesAsTheyAre()
    {
        var sub = new SubItem { UserAgent = "kept", RequestHeaders = null, ConvertTarget = null, Filter = null };

        new SvoRaySubscriptionOptions("", null, "", "").ApplyTo(sub);

        sub.UserAgent.Should().Be("kept");
        sub.RequestHeaders.Should().BeNull();
        sub.ConvertTarget.Should().BeNull();
        sub.Filter.Should().BeNull();
    }

    #endregion Add

    #region Edit

    [Test]
    public void Edit_UntouchedText_ShouldKeepTheStoredValue()
    {
        SvoRaySubscriptionEdit.Text(" spaced ", " spaced ", trim: true).Should().Be(" spaced ");
        SvoRaySubscriptionEdit.Text(null, "", trim: true).Should().BeNull();
    }

    [Test]
    public void Edit_ChangedText_ShouldBeTrimmedOnlyWhenAsked()
    {
        SvoRaySubscriptionEdit.Text("old", "  new  ", trim: true).Should().Be("new");
        SvoRaySubscriptionEdit.Text("old", "  new  ", trim: false).Should().Be("  new  ");
        SvoRaySubscriptionEdit.Text("old", "", trim: true).Should().Be("");
    }

    [Test]
    [Arguments(5, "5", true, 5)]
    [Arguments(5, "", true, 5)]
    [Arguments(5, "  ", true, 5)]
    [Arguments(5, " 7 ", true, 7)]
    [Arguments(5, "-2", true, -2)]
    [Arguments(5, "seven", false, 0)]
    public void Edit_Number_ShouldKeepTheStoredValueUnlessANewOneIsTyped(int stored, string text, bool ok, int expected)
    {
        SvoRaySubscriptionEdit.TryNumber(stored, text, out var value).Should().Be(ok);
        if (ok)
        {
            value.Should().Be(expected);
        }
    }

    #endregion Edit

    #region Fields

    [Test]
    public void Fields_ShouldPlaceEverySubscriptionPropertyExactlyOnce()
    {
        var listed = SvoRaySubscriptionFields.Basic
            .Concat(SvoRaySubscriptionFields.Expert)
            .Concat(SvoRaySubscriptionFields.OnCard)
            .Concat(SvoRaySubscriptionFields.NotEditable)
            .ToList();
        var properties = typeof(SubItem)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .ToList();

        listed.Should().OnlyHaveUniqueItems();
        listed.Should().BeEquivalentTo(properties,
            "a SubItem field the page does not place would be lost with SubEditWindow; add it to SvoRaySubscriptionFields and to the editor");
    }

    [Test]
    public void Fields_ShouldKeepWhatThePlanCallsBasicInTheBasicPart()
    {
        // One-window plan, 2.3: name, link and automatic update for everyone; the rest for experts.
        SvoRaySubscriptionFields.Basic.Should().BeEquivalentTo(
            [nameof(SubItem.Remarks), nameof(SubItem.Url), nameof(SubItem.AutoUpdateInterval)]);
    }

    #endregion Fields
}
