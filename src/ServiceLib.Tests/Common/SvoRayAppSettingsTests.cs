namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayAppSettingsTests
{
    private static Config ConfigWithCores(params (EConfigType Type, ECoreType Core)[] cores) => new()
    {
        CoreTypeItem = cores.Select(c => new CoreTypeItem { ConfigType = c.Type, CoreType = c.Core }).ToList()
    };

    [Test]
    public void CoreTypeEdit_ShouldReadTheLiveCoresAndAssumeXrayForMissingOnes()
    {
        var edit = new SvoRayCoreTypeEdit();

        edit.Load(ConfigWithCores((EConfigType.Hysteria2, ECoreType.sing_box)));

        edit.Get(EConfigType.Hysteria2).Should().Be("sing_box");
        edit.Get(EConfigType.VLESS).Should().Be("Xray");
        edit.HasChanges.Should().BeFalse();
    }

    [Test]
    public void CoreTypeEdit_ShouldWriteOnlyTheProtocolsTheUserChanged()
    {
        var config = ConfigWithCores((EConfigType.VLESS, ECoreType.Xray), (EConfigType.Trojan, ECoreType.Xray));
        var edit = new SvoRayCoreTypeEdit();
        edit.Load(config);
        edit.Set(EConfigType.VLESS, "sing_box");

        // Meanwhile something else moved Trojan to sing-box: the page must not put it back.
        config.CoreTypeItem.Single(i => i.ConfigType == EConfigType.Trojan).CoreType = ECoreType.sing_box;
        var written = edit.ApplyTo(config);

        written.Should().Equal(EConfigType.VLESS);
        config.CoreTypeItem.Single(i => i.ConfigType == EConfigType.VLESS).CoreType.Should().Be(ECoreType.sing_box);
        config.CoreTypeItem.Single(i => i.ConfigType == EConfigType.Trojan).CoreType.Should().Be(ECoreType.sing_box);
        edit.HasChanges.Should().BeTrue("the change counts as saved only once the config file is written");

        edit.Commit(written);
        edit.HasChanges.Should().BeFalse();
    }

    [Test]
    public void CoreTypeEdit_ShouldAddAnEntryForAProtocolTheConfigLacks()
    {
        var config = new Config();
        var edit = new SvoRayCoreTypeEdit();
        edit.Load(config);
        edit.Set(EConfigType.WireGuard, "sing_box");

        edit.ApplyTo(config);

        config.CoreTypeItem.Should().ContainSingle(i => i.ConfigType == EConfigType.WireGuard && i.CoreType == ECoreType.sing_box);
    }

    [Test]
    public void CoreTypeEdit_ShouldKeepAnUnsavedChoiceOverAReloadAndDropItOnDiscard()
    {
        var config = ConfigWithCores((EConfigType.VMess, ECoreType.Xray));
        var edit = new SvoRayCoreTypeEdit();
        edit.Load(config);
        edit.Set(EConfigType.VMess, "sing_box");

        edit.Load(config);
        edit.Get(EConfigType.VMess).Should().Be("sing_box");
        edit.HasChanges.Should().BeTrue();

        edit.Discard();
        edit.Get(EConfigType.VMess).Should().Be("Xray");
        edit.HasChanges.Should().BeFalse();
    }

    [Test]
    public void CoreTypeEdit_ShouldRefuseACoreAProtocolCannotRunOn()
    {
        var edit = new SvoRayCoreTypeEdit();
        edit.Load(new Config());

        var act = () => edit.Set(EConfigType.VMess, "mihomo");

        act.Should().Throw<ArgumentException>();
    }

    [Test]
    public void Hotkeys_ShouldOfferShowWindowAndSvoRaysActionsOnly()
    {
        SvoRayHotkeys.Actions.Should().Equal(EGlobalHotkey.ShowForm, SvoRayHotkeys.ToggleVpn, SvoRayHotkeys.SwitchMode);
        SvoRayHotkeys.Actions.Should().NotContain(action => SvoRayHotkeys.IsDropped(action));
        Enum.IsDefined(SvoRayHotkeys.ToggleVpn).Should().BeFalse("SvoRay's values must not clash with v2rayN's enum");
        Enum.IsDefined(SvoRayHotkeys.SwitchMode).Should().BeFalse();
    }

    [Test]
    public void Hotkeys_Merge_ShouldDropTheSystemProxyModesAndEmptyKeys()
    {
        List<KeyEventItem> page =
        [
            new() { EGlobalHotkey = SvoRayHotkeys.SwitchMode, Control = true, KeyCode = 45 },
            new() { EGlobalHotkey = EGlobalHotkey.SystemProxySet, Alt = true, KeyCode = 44 },
            new() { EGlobalHotkey = SvoRayHotkeys.ToggleVpn, Control = true, KeyCode = null },
            new() { EGlobalHotkey = EGlobalHotkey.ShowForm, Shift = true, KeyCode = 46 },
        ];

        var merged = SvoRayHotkeys.Merge(page);

        merged.Select(i => i.EGlobalHotkey).Should().Equal(EGlobalHotkey.ShowForm, SvoRayHotkeys.SwitchMode);
        merged[0].Should().NotBeSameAs(page[3]);
        merged[0].Shift.Should().BeTrue();
    }

    [Test]
    public void Hotkeys_SameBindings_ShouldIgnoreOrderAndEmptyItems()
    {
        List<KeyEventItem> a =
        [
            new() { EGlobalHotkey = EGlobalHotkey.ShowForm, Control = true, KeyCode = 46 },
            new() { EGlobalHotkey = SvoRayHotkeys.ToggleVpn, KeyCode = null },
        ];
        List<KeyEventItem> b = [new() { EGlobalHotkey = EGlobalHotkey.ShowForm, Control = true, KeyCode = 46 }];

        SvoRayHotkeys.SameBindings(a, b).Should().BeTrue();
        b[0].Alt = true;
        SvoRayHotkeys.SameBindings(a, b).Should().BeFalse();
    }

    [Test]
    public void Hotkeys_ShouldSurviveTheConfigFile()
    {
        var item = new KeyEventItem { EGlobalHotkey = SvoRayHotkeys.ToggleVpn, Control = true, KeyCode = 45 };

        var back = JsonUtils.Deserialize<KeyEventItem>(JsonUtils.Serialize(item));

        back!.EGlobalHotkey.Should().Be(SvoRayHotkeys.ToggleVpn);
    }

    [Test]
    public void UpdateChecks_ShouldShowOnlyTheGeoFilesAndUntickTheRest()
    {
        List<CheckUpdateModel> models =
        [
            new() { CoreType = ECoreType.Xray, IsSelected = true },
            new() { CoreType = ECoreType.mihomo, IsSelected = true, IsCheckPreRelease = true },
            new() { CoreType = ECoreType.sing_box, IsSelected = true },
            new() { CoreType = ECoreType.v2rayN, IsSelected = true },
            new() { IsGeoFile = true, IsSelected = true },
        ];

        SvoRayUpdateChecks.UntickHidden(models);

        models.Where(SvoRayUpdateChecks.IsShown).Select(m => m.CoreTypeForStorage).Should().Equal("GeoFiles");
        models.Where(m => !SvoRayUpdateChecks.IsShown(m)).Should().OnlyContain(m => m.IsSelected == false && !m.IsCheckPreRelease);
        models.Where(SvoRayUpdateChecks.IsShown).Should().OnlyContain(m => m.IsSelected == true);
    }

    [Test]
    public void SupportLinks_ShouldPointAtV2rayNAndTheShippedCores()
    {
        SvoRaySupportLinks.V2rayN.Should().Be("https://github.com/2dust/v2rayN");
        SvoRaySupportLinks.Cores().Should().Equal(
            ("Xray", "https://github.com/XTLS/Xray-core"),
            ("sing-box", "https://github.com/SagerNet/sing-box"));
    }

    [Test]
    public void SupportLinks_FreeTurn_ShouldOpenTheGuideInTheUiLanguageAndTheClientsProject()
    {
        var repo = $"https://github.com/{SvoRayAppUpdate.Repository}/blob/main/docs/guide";
        SvoRaySupportLinks.FreeTurnGuide("ru").Should().Be($"{repo}/ru/freeturn.md");
        SvoRaySupportLinks.FreeTurnGuide("en").Should().Be($"{repo}/en/freeturn.md");
        SvoRaySupportLinks.FreeTurnGuide(null).Should().Be($"{repo}/en/freeturn.md");

        // The project the pinned client is downloaded from.
        var cores = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "build", "cores.json"));
        cores.Should().Contain($"\"{SvoRaySupportLinks.FreeTurnProject}/releases/download/");
    }

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "build", "cores.json")))
            {
                return dir.FullName;
            }
        }
        throw new DirectoryNotFoundException("build/cores.json not found above the test assembly");
    }

    [Test]
    public void AppSettingsRules_ShouldRefuseCountsBelowTheirMinimum()
    {
        var timeout = SvoRaySettingsCatalog.KeyOf(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedTestTimeout));
        var threads = SvoRaySettingsCatalog.KeyOf(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.MixedConcurrencyCount));
        var geo = SvoRaySettingsCatalog.KeyOf(nameof(Config.GuiItem), nameof(GUIItem.AutoUpdateInterval));
        var url = SvoRaySettingsCatalog.KeyOf(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedTestUrl));

        SvoRayAppSettingsRules.IsValid(timeout, 0).Should().BeFalse();
        SvoRayAppSettingsRules.IsValid(timeout, 9).Should().BeFalse("ConfigHandler raises it to 10 at the next start");
        SvoRayAppSettingsRules.IsValid(timeout, 10).Should().BeTrue();
        SvoRayAppSettingsRules.IsValid(threads, Global.SpeedTestConcurrencyCountMin - 1).Should().BeFalse();
        SvoRayAppSettingsRules.IsValid(geo, 0).Should().BeTrue("0 turns the geo update off");
        SvoRayAppSettingsRules.IsValid(geo, -1).Should().BeFalse();
        SvoRayAppSettingsRules.IsValid(url, "").Should().BeTrue();
    }

    [Test]
    public void AppSettingsRules_RestartList_ShouldBeInTheCatalog()
    {
        foreach (var key in SvoRayAppSettingsRules.NeedRestart)
        {
            SvoRaySettingsCatalog.TryGet(key, out _).Should().BeTrue($"{key} is shown on the App page");
        }
        SvoRayAppSettingsRules.NeedsRestart([SvoRaySettingsCatalog.KeyOf(nameof(Config.GuiItem), nameof(GUIItem.EnableHWA))]).Should().BeTrue();
        SvoRayAppSettingsRules.NeedsRestart([SvoRaySettingsCatalog.KeyOf(nameof(Config.GuiItem), nameof(GUIItem.KeepOlderDedupl))]).Should().BeFalse();
    }

    [Test]
    public void AppPageKeys_ShouldBeEditableAndExpertOnlyWhereThePlanSaysSo()
    {
        string[] basic =
        [
            SvoRaySettingsCatalog.KeyOf(nameof(Config.UiItem), nameof(UIItem.AutoHideStartup)),
            SvoRaySettingsCatalog.KeyOf(nameof(Config.GuiItem), nameof(GUIItem.AutoUpdateInterval)),
        ];
        string[] expert =
        [
            SvoRaySettingsCatalog.KeyOf(nameof(Config.UiItem), nameof(UIItem.CurrentFontFamily)),
            SvoRaySettingsCatalog.KeyOf(nameof(Config.WebDavItem), nameof(WebDavItem.Password)),
            SvoRaySettingsCatalog.KeyOf(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedPingTestUrl)),
            SvoRaySettingsCatalog.KeyOf(nameof(Config.GuiItem), nameof(GUIItem.KeepOlderDedupl)),
        ];

        foreach (var key in basic.Concat(expert))
        {
            SvoRaySettingsCatalog.IsReadOnly(key).Should().BeFalse(key);
        }
        basic.Should().OnlyContain(key => SvoRaySettingsCatalog.IsVisible(key, false));
        expert.Should().OnlyContain(key => !SvoRaySettingsCatalog.IsVisible(key, false) && SvoRaySettingsCatalog.IsVisible(key, true));
    }

    [Test]
    public void WebDavFields_ShouldBeEditedThroughTheSettingsEdit()
    {
        var url = SvoRaySettingsCatalog.KeyOf(nameof(Config.WebDavItem), nameof(WebDavItem.Url));
        var password = SvoRaySettingsCatalog.KeyOf(nameof(Config.WebDavItem), nameof(WebDavItem.Password));
        var config = new Config { WebDavItem = new WebDavItem { Url = "https://dav.example/", Password = "old" } };
        var edit = new SvoRaySettingsEdit([url, password]);
        edit.Load(config);

        edit.SetValue(password, "new");
        var result = edit.ApplyTo(config);

        result.WrittenKeys.Should().Equal(password);
        result.ReloadsCore.Should().BeFalse();
        config.WebDavItem.Password.Should().Be("new");
        config.WebDavItem.Url.Should().Be("https://dav.example/");
    }

    [Test]
    public void AppSettingsRules_TimeoutMinimum_ShouldMatchWhatTheConfigLoaderKeeps()
    {
        var source = File.ReadAllText(FindRepoFile("src", "ServiceLib", "Handler", "ConfigHandler.cs"));

        source.Should().Contain($"SpeedTestTimeout < {SvoRayAppSettingsRules.MinSpeedTestTimeout}");
    }

    [Test]
    public void UpdateChecks_FailureText_ShouldCarryTheMessage()
    {
        SvoRayUpdateChecks.FailureText(new TimeoutException("api.github.com timed out")).Should().EndWith("api.github.com timed out");
        SvoRayUpdateChecks.FailureText(new Exception("")).Should().Be(ResUI.OperationFailed);
    }

    private static string FindRepoFile(params string[] parts)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine([dir.FullName, .. parts]);
            if (File.Exists(path))
            {
                return path;
            }
        }
        throw new FileNotFoundException($"{Path.Combine(parts)} not found above {AppContext.BaseDirectory}");
    }
}
