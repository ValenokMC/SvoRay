using ServiceLib.Common;
using ServiceLib.Handler;
using ServiceLib.Models.Configs;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayAutoInstallTests
{
    private static readonly DateTimeOffset Offered = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Version Current = new(0, 8, 1, 0);
    private static readonly Version Next = new(0, 8, 2);

    private static readonly SvoRayAutoInstallSituation Away = new(GameRunning: false, Idle: TimeSpan.FromMinutes(30), InTray: true, Busy: false);
    private static readonly SvoRayAutoInstallSituation Active = new(GameRunning: false, Idle: TimeSpan.FromSeconds(5), InTray: false, Busy: false);

    private static SvoRayItem OfferedItem(Version version, DateTimeOffset at)
    {
        var item = new SvoRayItem();
        SvoRayAutoInstall.NoteOffered(item, version, Current, at);
        return item;
    }

    // --- the setting's default ---

    [Test]
    public void Setting_ShouldBeOnForANewConfig()
    {
        new SvoRayItem().AutoInstallUpdates.Should().BeTrue();
        var config = new Config();
        ConfigHandler.MigrateSvoRayItem(WithGui(config));
        config.SvoRayItem.AutoInstallUpdates.Should().BeTrue();
    }

    [Test]
    public void Setting_ShouldBeOnForAConfigWrittenByAnEarlierBuild()
    {
        // 0.8.1 wrote SvoRayItem without the field.
        var config = JsonUtils.Deserialize<Config>("""{ "SvoRayItem": { "Mode": 1, "KillSwitch": true, "UpdateOfferedVersion": "0.8.1" } }""")!;
        ConfigHandler.MigrateSvoRayItem(WithGui(config));

        config.SvoRayItem.AutoInstallUpdates.Should().BeTrue();
        config.SvoRayItem.KillSwitch.Should().BeTrue();
    }

    [Test]
    public void Setting_ShouldKeepAnOffChoiceAcrossASave()
    {
        var config = JsonUtils.Deserialize<Config>("""{ "SvoRayItem": { "AutoInstallUpdates": false } }""")!;
        ConfigHandler.MigrateSvoRayItem(WithGui(config));
        config.SvoRayItem.AutoInstallUpdates.Should().BeFalse();

        var again = JsonUtils.Deserialize<Config>(JsonUtils.Serialize(config))!;
        again.SvoRayItem.AutoInstallUpdates.Should().BeFalse();
    }

    [Test]
    public void Setting_ShouldBeABasicAppSettingThatDoesNotReloadTheCore()
    {
        var key = SvoRaySettingsCatalog.KeyOf(nameof(Config.SvoRayItem), nameof(SvoRayItem.AutoInstallUpdates));
        SvoRaySettingsCatalog.IsVisible(key, false).Should().BeTrue();
        SvoRaySettingsCatalog.IsReadOnly(key).Should().BeFalse();
        SvoRaySettingsCatalog.Get(key).ReloadsCore.Should().BeFalse();
    }

    private static Config WithGui(Config config)
    {
        config.GuiItem ??= new GUIItem();
        return config;
    }

    // --- the seven days ---

    [Test]
    public void NotYet_ForAWeekAfterTheFirstOffer()
    {
        var item = OfferedItem(Next, Offered);

        SvoRayAutoInstall.Decide(item, Current, Next, Offered.AddDays(6).AddHours(23), Away).Should().Be(ESvoRayAutoInstallStep.NotYet);
        SvoRayAutoInstall.Decide(item, Current, Next, Offered.AddDays(7), Away).Should().Be(ESvoRayAutoInstallStep.Install);
    }

    [Test]
    public void Later_ShouldNotResetTheWeek()
    {
        var item = OfferedItem(Next, Offered);
        // "Later" is the window's snooze: it writes UpdateOfferedVersion/At, and the next checks offer again.
        item.UpdateOfferedVersion = "0.8.2";
        item.UpdateOfferedAt = Offered.AddDays(3).ToUnixTimeSeconds();
        SvoRayAutoInstall.NoteOffered(item, Next, Current, Offered.AddDays(3));
        SvoRayAutoInstall.NoteOffered(item, Next, Current, Offered.AddDays(6));

        item.UpdateFirstOfferedAt.Should().Be(Offered.ToUnixTimeSeconds());
        SvoRayAutoInstall.Decide(item, Current, Next, Offered.AddDays(7).AddMinutes(1), Away).Should().Be(ESvoRayAutoInstallStep.Install);
    }

    [Test]
    public void NewerVersion_ShouldNotRestartTheClockWhileAnOlderOfferIsPending()
    {
        var item = OfferedItem(Next, Offered);
        var newer = new Version(0, 8, 3);
        SvoRayAutoInstall.NoteOffered(item, newer, Current, Offered.AddDays(5));

        item.UpdateFirstOfferedVersion.Should().Be("0.8.2");
        item.UpdateFirstOfferedAt.Should().Be(Offered.ToUnixTimeSeconds());
        // The newest release is what gets installed, on the oldest offer's date.
        SvoRayAutoInstall.Decide(item, Current, newer, Offered.AddDays(7), Away).Should().Be(ESvoRayAutoInstallStep.Install);
    }

    [Test]
    public void NewerVersion_ShouldStartANewWeekOnceTheEarlierOneIsInstalled()
    {
        var item = OfferedItem(Next, Offered);
        var installed = new Version(0, 8, 2, 0);
        var newer = new Version(0, 8, 3);

        SvoRayAutoInstall.NoteOffered(item, newer, installed, Offered.AddDays(10));

        item.UpdateFirstOfferedVersion.Should().Be("0.8.3");
        item.UpdateFirstOfferedAt.Should().Be(Offered.AddDays(10).ToUnixTimeSeconds());
        SvoRayAutoInstall.Decide(item, installed, newer, Offered.AddDays(12), Away).Should().Be(ESvoRayAutoInstallStep.NotYet);
    }

    [Test]
    public void FirstOfferInTheFuture_ShouldCountFromNow()
    {
        var item = OfferedItem(Next, Offered.AddYears(1));
        SvoRayAutoInstall.NoteOffered(item, Next, Current, Offered);

        item.UpdateFirstOfferedAt.Should().Be(Offered.ToUnixTimeSeconds());
        SvoRayAutoInstall.Decide(item, Current, Next, Offered.AddDays(1), Away).Should().Be(ESvoRayAutoInstallStep.NotYet);
    }

    [Test]
    public void NothingPending_WhenNothingNewerOrNothingOffered()
    {
        var item = OfferedItem(Next, Offered);
        var late = Offered.AddDays(30);

        SvoRayAutoInstall.Decide(item, Current, null, late, Away).Should().Be(ESvoRayAutoInstallStep.NothingPending);
        SvoRayAutoInstall.Decide(item, new Version(0, 8, 2, 0), Next, late, Away).Should().Be(ESvoRayAutoInstallStep.NothingPending, "the same version is running");
        SvoRayAutoInstall.Decide(item, new Version(0, 9, 0, 0), Next, late, Away).Should().Be(ESvoRayAutoInstallStep.NothingPending, "an older release");
        SvoRayAutoInstall.Decide(new SvoRayItem(), Current, Next, late, Away).Should().Be(ESvoRayAutoInstallStep.NothingPending, "never offered");

        // Offering an older or the same version records nothing.
        var none = new SvoRayItem();
        SvoRayAutoInstall.NoteOffered(none, new Version(0, 8, 1), Current, Offered);
        none.UpdateFirstOfferedVersion.Should().BeNull();
    }

    [Test]
    public void SettingOff_ShouldLeaveItToTheButtons()
    {
        var item = OfferedItem(Next, Offered);
        item.AutoInstallUpdates = false;

        SvoRayAutoInstall.Decide(item, Current, Next, Offered.AddDays(30), Away).Should().Be(ESvoRayAutoInstallStep.Off);
        SvoRayAutoInstall.CheckDue(item, Current, Next, Offered.AddDays(30)).Should().Be(ESvoRayAutoInstallStep.Off);
    }

    // --- the moment ---

    [Test]
    public void Game_ShouldHoldItBackEvenPastTheDeadline()
    {
        var item = OfferedItem(Next, Offered);
        var playing = Away with { GameRunning = true };

        SvoRayAutoInstall.Decide(item, Current, Next, Offered.AddDays(7), playing).Should().Be(ESvoRayAutoInstallStep.WaitForGame);
        SvoRayAutoInstall.Decide(item, Current, Next, Offered.AddDays(30), playing).Should().Be(ESvoRayAutoInstallStep.WaitForGame);
    }

    [Test]
    public void Idle_ShouldBeTheMoment()
    {
        var item = OfferedItem(Next, Offered);
        var due = Offered.AddDays(7).AddHours(1);

        SvoRayAutoInstall.Decide(item, Current, Next, due, Active).Should().Be(ESvoRayAutoInstallStep.WaitForIdle);
        SvoRayAutoInstall.Decide(item, Current, Next, due, Active with { Idle = TimeSpan.FromMinutes(9) }).Should().Be(ESvoRayAutoInstallStep.WaitForIdle);
        SvoRayAutoInstall.Decide(item, Current, Next, due, Active with { Idle = TimeSpan.FromMinutes(10) }).Should().Be(ESvoRayAutoInstallStep.Install);
        // In the tray a shorter pause will do; a user typing right now is left alone.
        SvoRayAutoInstall.Decide(item, Current, Next, due, Active with { InTray = true, Idle = TimeSpan.FromSeconds(30) }).Should().Be(ESvoRayAutoInstallStep.WaitForIdle);
        SvoRayAutoInstall.Decide(item, Current, Next, due, Active with { InTray = true, Idle = TimeSpan.FromMinutes(2) }).Should().Be(ESvoRayAutoInstallStep.Install);
    }

    [Test]
    public void Deadline_ShouldInstallWithinADayEvenIfTheUserIsNeverAway()
    {
        var item = OfferedItem(Next, Offered);
        var due = Offered + SvoRayAutoInstall.GracePeriod;

        SvoRayAutoInstall.Decide(item, Current, Next, due + SvoRayAutoInstall.IdleWait - TimeSpan.FromMinutes(1), Active)
            .Should().Be(ESvoRayAutoInstallStep.WaitForIdle);
        SvoRayAutoInstall.Decide(item, Current, Next, due + SvoRayAutoInstall.IdleWait, Active).Should().Be(ESvoRayAutoInstallStep.Install);
    }

    [Test]
    public void Busy_ShouldWait()
    {
        var item = OfferedItem(Next, Offered);
        SvoRayAutoInstall.Decide(item, Current, Next, Offered.AddDays(30), Away with { Busy = true }).Should().Be(ESvoRayAutoInstallStep.WaitWhileBusy);
    }

    // --- failures ---

    [Test]
    public void FailedInstalls_ShouldBeRetriedThenLeftToTheButtons()
    {
        var item = OfferedItem(Next, Offered);
        var late = Offered.AddDays(8);

        for (var attempt = 1; attempt < SvoRayAutoInstall.MaxAttempts; attempt++)
        {
            SvoRayAutoInstall.RecordAttempt(item, Next);
            SvoRayAutoInstall.Decide(item, Current, Next, late, Away).Should().Be(ESvoRayAutoInstallStep.Install, $"after {attempt} failed attempts");
        }
        SvoRayAutoInstall.RecordAttempt(item, Next);
        SvoRayAutoInstall.Attempts(item, Next).Should().Be(SvoRayAutoInstall.MaxAttempts);
        SvoRayAutoInstall.Decide(item, Current, Next, late, Away).Should().Be(ESvoRayAutoInstallStep.GivenUp);

        // A newer release gets attempts of its own.
        var newer = new Version(0, 8, 3);
        SvoRayAutoInstall.Attempts(item, newer).Should().Be(0);
        SvoRayAutoInstall.Decide(item, Current, newer, late, Away).Should().Be(ESvoRayAutoInstallStep.Install);
        SvoRayAutoInstall.RecordAttempt(item, newer);
        SvoRayAutoInstall.Attempts(item, newer).Should().Be(1);
    }

    [Test]
    public void IdleFrom_ShouldSurviveTheTickCountWrapping()
    {
        SvoRayAutoInstall.IdleFrom(10_000, 4_000).Should().Be(TimeSpan.FromSeconds(6));
        SvoRayAutoInstall.IdleFrom(1_000, uint.MaxValue - 999).Should().Be(TimeSpan.FromSeconds(2));
        SvoRayAutoInstall.IdleFrom(5, 5).Should().Be(TimeSpan.Zero);
    }
}
