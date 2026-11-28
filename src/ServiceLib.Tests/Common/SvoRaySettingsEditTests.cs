namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRaySettingsEditTests
{
    private static readonly string LocalPort = SvoRaySettingsCatalog.KeyOf(nameof(Config.Inbound), nameof(InItem.LocalPort));
    private static readonly string AllowLan = SvoRaySettingsCatalog.KeyOf(nameof(Config.Inbound), nameof(InItem.AllowLANConn));
    private static readonly string Fragment = SvoRaySettingsCatalog.KeyOf(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.EnableFragment));
    private static readonly string FragmentPackets = SvoRaySettingsCatalog.KeyOf(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Packets));
    private static readonly string Fingerprint = SvoRaySettingsCatalog.KeyOf(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.DefFingerprint));
    private static readonly string TunStack = SvoRaySettingsCatalog.KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.Stack));
    private static readonly string TunExclude = SvoRaySettingsCatalog.KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.RouteExcludeAddress));
    private static readonly string IcmpRouting = SvoRaySettingsCatalog.KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.IcmpRouting));
    private static readonly string ShowExpert = SvoRaySettingsCatalog.KeyOf(nameof(Config.SvoRayItem), nameof(SvoRayItem.ShowExpertSettings));

    private static Config NewConfig() => new()
    {
        Inbound = [new InItem { LocalPort = 10808, Protocol = "socks" }],
        CoreBasicItem = new CoreBasicItem { DefFingerprint = "chrome" },
        TunModeItem = new TunModeItem { Stack = "gvisor", Mtu = 1500, IcmpRouting = "rule", RouteExcludeAddress = ["1.2.3.4/32"] },
        SimpleDNSItem = new SimpleDNSItem(),
        SvoRayItem = new SvoRayItem(),
        GuiItem = new GUIItem()
    };

    [Test]
    public void Load_ShouldReadTheLiveValuesAndTheFirstInbound()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort, Fingerprint, TunStack]);

        edit.Load(config);

        edit.GetValue(LocalPort).Should().Be(10808);
        edit.GetValue(Fingerprint).Should().Be("chrome");
        edit.GetValue(TunStack).Should().Be("gvisor");
        edit.HasChanges.Should().BeFalse();
    }

    [Test]
    public void TwoPages_ShouldNotPutBackEachOthersOldValues()
    {
        // The reason this edit exists: page instances live all session, and a page that saved
        // every field it loaded would undo what another page saved in between.
        var config = NewConfig();
        var network = new SvoRaySettingsEdit([LocalPort, AllowLan, Fingerprint]);
        var bypass = new SvoRaySettingsEdit([Fragment, Fingerprint]);
        network.Load(config);
        bypass.Load(config);

        bypass.SetValue(Fingerprint, "firefox");
        bypass.SetValue(Fragment, true);
        bypass.ApplyTo(config).Commit();

        network.SetValue(LocalPort, 20808);
        var result = network.ApplyTo(config);
        result.Commit();

        result.WrittenKeys.Should().Equal(LocalPort);
        config.Inbound[0].LocalPort.Should().Be(20808);
        config.CoreBasicItem.DefFingerprint.Should().Be("firefox");
        config.CoreBasicItem.EnableFragment.Should().BeTrue();
    }

    [Test]
    public void Load_ShouldKeepTheUsersUnsavedValueAndRefreshTheRest()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort, Fingerprint]);
        edit.Load(config);
        edit.SetValue(LocalPort, 20808);

        config.CoreBasicItem.DefFingerprint = "safari";
        config.Inbound[0].LocalPort = 30808;
        edit.Load(config);

        edit.GetValue(Fingerprint).Should().Be("safari");
        edit.IsChanged(Fingerprint).Should().BeFalse();
        edit.GetValue(LocalPort).Should().Be(20808);
        edit.IsChanged(LocalPort).Should().BeTrue();
    }

    [Test]
    public void Load_ShouldDropAChangeTheConfigNowAlreadyHas()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort]);
        edit.Load(config);
        edit.SetValue(LocalPort, 20808);

        config.Inbound[0].LocalPort = 20808;
        edit.Load(config);

        edit.HasChanges.Should().BeFalse();
    }

    [Test]
    public void SetValue_BackToTheLoadedValue_ShouldClearTheChange()
    {
        var edit = new SvoRaySettingsEdit([LocalPort]);
        edit.Load(NewConfig());

        edit.SetValue(LocalPort, 20808);
        edit.HasChanges.Should().BeTrue();
        edit.ChangedKeys.Should().Equal(LocalPort);

        edit.SetValue(LocalPort, 10808);
        edit.HasChanges.Should().BeFalse();
    }

    [Test]
    public void ReadOnlySettings_ShouldNeverBeWritten()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([TunStack, IcmpRouting]);
        edit.Load(config);

        var act = () => edit.SetValue(TunStack, "system");

        act.Should().Throw<InvalidOperationException>();
        edit.IsReadOnly(TunStack).Should().BeTrue();
        edit.IsReadOnly(IcmpRouting).Should().BeFalse();

        // What the config says by the time of the save is left alone, whatever the page loaded.
        config.TunModeItem.Stack = "mixed";
        edit.SetValue(IcmpRouting, "direct");
        edit.ApplyTo(config).WrittenKeys.Should().Equal(IcmpRouting);
        config.TunModeItem.Stack.Should().Be("mixed");
    }

    [Test]
    public void Commit_ShouldLeaveNoChangesAndTheResultSayWhetherTheCoreReloads()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort, Fingerprint]);
        edit.Load(config);

        edit.SetValue(Fingerprint, "firefox");
        var first = edit.ApplyTo(config);
        first.Commit();
        first.ReloadsCore.Should().BeTrue();
        config.CoreBasicItem.DefFingerprint.Should().Be("firefox");
        edit.HasChanges.Should().BeFalse();

        edit.SetValue(LocalPort, 20808);
        var second = edit.ApplyTo(config);
        second.ReloadsCore.Should().BeTrue();
        second.Commit();

        edit.ApplyTo(config).WrittenKeys.Should().BeEmpty();
    }

    [Test]
    public void AppOnlySettings_ShouldNotReloadTheCore()
    {
        // The page also tells SvoRayExpertMode after the save, so the expert groups follow.
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([ShowExpert]);
        edit.Load(config);

        edit.SetValue(ShowExpert, true);
        var result = edit.ApplyTo(config);

        result.WrittenKeys.Should().Equal(ShowExpert);
        result.ReloadsCore.Should().BeFalse();
        config.SvoRayItem.ShowExpertSettings.Should().BeTrue();
    }

    [Test]
    public void BeforeTheCommit_TheEditShouldKeepItsChanges()
    {
        // The config file is written between ApplyTo and Commit; until it is, the save bar stays.
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort]);
        edit.Load(config);
        edit.SetValue(LocalPort, 20808);

        edit.ApplyTo(config);

        config.Inbound[0].LocalPort.Should().Be(20808);
        edit.HasChanges.Should().BeTrue();
    }

    [Test]
    public void Undo_AfterAFailedSave_ShouldRestoreTheConfigAndKeepTheChangesForAnotherTry()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort, Fingerprint]);
        edit.Load(config);
        edit.SetValue(LocalPort, 20808);
        edit.SetValue(Fingerprint, "firefox");

        var failed = edit.ApplyTo(config);
        failed.Undo();

        // A later save of anything else must not write these values after all.
        config.Inbound[0].LocalPort.Should().Be(10808);
        config.CoreBasicItem.DefFingerprint.Should().Be("chrome");
        edit.HasChanges.Should().BeTrue();
        edit.ChangedKeys.Should().Equal(LocalPort, Fingerprint);

        var retry = edit.ApplyTo(config);
        retry.WrittenKeys.Should().Equal(LocalPort, Fingerprint);
        retry.Commit();
        config.Inbound[0].LocalPort.Should().Be(20808);
        edit.HasChanges.Should().BeFalse();
    }

    [Test]
    public void AResult_ShouldBeCommittedOrUndoneOnce()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort]);
        edit.Load(config);
        edit.SetValue(LocalPort, 20808);
        var result = edit.ApplyTo(config);
        result.Commit();

        ((Action)result.Undo).Should().Throw<InvalidOperationException>();
        config.Inbound[0].LocalPort.Should().Be(20808);
    }

    [Test]
    public void Commit_ShouldKeepAChangeMadeWhileTheSaveRan()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort]);
        edit.Load(config);
        edit.SetValue(LocalPort, 20808);
        var result = edit.ApplyTo(config);

        edit.SetValue(LocalPort, 30808);
        result.Commit();

        edit.IsChanged(LocalPort).Should().BeTrue();
        edit.GetValue(LocalPort).Should().Be(30808);
    }

    [Test]
    public void ClearingAnEmptyText_ShouldBeNoChange()
    {
        var config = NewConfig();
        config.CoreBasicItem.DefFingerprint = null!;
        var edit = new SvoRaySettingsEdit([Fingerprint]);
        edit.Load(config);

        edit.SetValue(Fingerprint, "");

        edit.HasChanges.Should().BeFalse();
        edit.ApplyTo(config).WrittenKeys.Should().BeEmpty();
        config.CoreBasicItem.DefFingerprint.Should().BeNull();
    }

    [Test]
    public void Discard_ShouldPutTheLoadedValuesBack()
    {
        var config = NewConfig();
        var edit = new SvoRaySettingsEdit([LocalPort, Fingerprint]);
        edit.Load(config);
        edit.SetValue(LocalPort, 20808);
        edit.SetValue(Fingerprint, "firefox");

        edit.Discard();

        edit.HasChanges.Should().BeFalse();
        edit.GetValue(LocalPort).Should().Be(10808);
        edit.ApplyTo(config).WrittenKeys.Should().BeEmpty();
        config.Inbound[0].LocalPort.Should().Be(10808);
    }

    [Test]
    public void SetValue_ShouldConvertTextAndRejectWhatDoesNotConvert()
    {
        var edit = new SvoRaySettingsEdit([LocalPort, Fragment]);
        edit.Load(NewConfig());

        edit.SetValue(LocalPort, " 20808 ");
        edit.GetValue(LocalPort).Should().Be(20808);
        edit.SetValue(Fragment, "true");
        edit.GetValue(Fragment).Should().Be(true);

        ((Action)(() => edit.SetValue(LocalPort, "port"))).Should().Throw<ArgumentException>();
        ((Action)(() => edit.SetValue(LocalPort, null))).Should().Throw<ArgumentException>();
        edit.GetValue(LocalPort).Should().Be(20808);
    }

    [Test]
    public void Lists_ShouldBeComparedByContentAndNotShared()
    {
        var config = NewConfig();
        var key = SvoRaySettingsCatalog.KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.RouteExcludeAddress));
        var edit = new SvoRaySettingsEdit([key]);
        edit.Load(config);

        var shown = (List<string>)edit.GetValue(key)!;
        shown.Add("5.6.7.8/32");

        // The page changed its copy, not the config's list.
        config.TunModeItem.RouteExcludeAddress.Should().Equal("1.2.3.4/32");
        edit.IsChanged(key).Should().BeTrue();
        key.Should().Be(TunExclude);
    }

    [Test]
    public void AMissingOptionalItem_ShouldBeCreatedOnWrite()
    {
        var config = NewConfig();
        config.Fragment4RayItem = null;
        var edit = new SvoRaySettingsEdit([FragmentPackets]);
        edit.Load(config);
        edit.GetValue(FragmentPackets).Should().BeNull();

        edit.SetValue(FragmentPackets, "tlshello");
        edit.ApplyTo(config).Commit();

        config.Fragment4RayItem.Should().NotBeNull();
        config.Fragment4RayItem!.Packets.Should().Be("tlshello");
    }

    [Test]
    public void KeysOutsideTheCatalogOrTheEdit_ShouldThrow()
    {
        ((Action)(() => _ = new SvoRaySettingsEdit(["TunModeItem.NoSuchSetting"]))).Should().Throw<KeyNotFoundException>();

        var edit = new SvoRaySettingsEdit([LocalPort]);
        ((Action)(() => edit.GetValue(Fingerprint))).Should().Throw<KeyNotFoundException>();
    }

    [Test]
    public void EveryCatalogKey_ShouldBeReadableFromANewConfig()
    {
        var edit = new SvoRaySettingsEdit(SvoRaySettingsCatalog.All.Select(setting => setting.Key));

        var act = () => edit.Load(NewConfig());

        act.Should().NotThrow();
    }
}
