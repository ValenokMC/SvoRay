namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayRoutingDraftTests
{
    private static SvoRayItem Settings() => new()
    {
        RoutingMode = ESvoRayRoutingMode.BypassListed,
        UseServerRouting = true,
        RuleDomains = ["example.com", "example.org"],
        CustomGameFolders = [@"D:\Games\One"],
    };

    [Test]
    public void Load_ShouldShowTheSettingsWithoutChanges()
    {
        var draft = new SvoRayRoutingDraft();
        draft.Load(Settings());

        draft.Mode.Should().Be(ESvoRayRoutingMode.BypassListed);
        draft.UseServerRouting.Should().BeTrue();
        draft.Domains.Should().Equal("example.com", "example.org");
        draft.GameFolders.Should().Equal(@"D:\Games\One");
        draft.HasChanges.Should().BeFalse();
    }

    [Test]
    public void EveryKindOfEdit_ShouldCountAsAChange_AndUndoingItShouldNot()
    {
        var draft = new SvoRayRoutingDraft();
        draft.Load(Settings());

        draft.Mode = ESvoRayRoutingMode.ProxyListed;
        draft.HasChanges.Should().BeTrue();
        draft.Mode = ESvoRayRoutingMode.BypassListed;
        draft.HasChanges.Should().BeFalse();

        draft.UseServerRouting = false;
        draft.HasChanges.Should().BeTrue();
        draft.UseServerRouting = true;
        draft.HasChanges.Should().BeFalse();

        draft.BypassTorrents = false;
        draft.HasChanges.Should().BeTrue();
        draft.BypassTorrents = true;
        draft.HasChanges.Should().BeFalse();

        draft.RemoveDomain("example.org").Should().BeTrue();
        draft.HasChanges.Should().BeTrue();
        draft.AddDomains(["example.org"]);
        draft.HasChanges.Should().BeFalse();

        draft.RemoveGameFolder(@"D:\Games\One").Should().BeTrue();
        draft.HasChanges.Should().BeTrue();
    }

    [Test]
    public void Changed_ShouldBeRaisedForEdits_AndOnceForALoad()
    {
        var draft = new SvoRayRoutingDraft();
        var raised = 0;
        draft.Changed += (_, _) => raised++;

        draft.Load(Settings());
        raised.Should().Be(1, "a load fills both lists but is one change of the page");

        draft.BypassTorrents = false;
        draft.AddDomains(["new.example"]);
        draft.Mode = ESvoRayRoutingMode.ProxyListed;
        raised.Should().Be(4);
    }

    [Test]
    public void AddDomains_ShouldSkipTheOnesListedAlready_WhateverTheirCase()
    {
        var draft = new SvoRayRoutingDraft();
        draft.Load(Settings());

        var added = draft.AddDomains(["EXAMPLE.com", "new.example", "new.example", ""]);

        added.Should().Be(1);
        draft.Domains.Should().Equal("example.com", "example.org", "new.example");
    }

    [Test]
    public void ApplyTo_ShouldWriteCopies_AndLeaveTheDraftChangedUntilLoaded()
    {
        var draft = new SvoRayRoutingDraft();
        var settings = Settings();
        draft.Load(settings);
        draft.Mode = ESvoRayRoutingMode.ProxyListed;
        draft.UseServerRouting = false;
        draft.BypassTorrents = false;
        draft.AddDomains(["new.example"]);

        draft.ApplyTo(settings);

        settings.RoutingMode.Should().Be(ESvoRayRoutingMode.ProxyListed);
        settings.UseServerRouting.Should().BeFalse();
        settings.BypassTorrents.Should().BeFalse();
        settings.RuleDomains.Should().Equal("example.com", "example.org", "new.example");
        settings.CustomGameFolders.Should().Equal(@"D:\Games\One");
        draft.HasChanges.Should().BeTrue("a save that fails after writing must keep the edits");

        draft.AddDomains(["later.example"]);
        settings.RuleDomains.Should().NotContain("later.example", "the settings get a copy, not the draft's list");

        draft.Load(settings);
        draft.HasChanges.Should().BeFalse();
    }

    [Test]
    public void AddRussiaPreset_ShouldSwitchAnOnlyListedDraftToBypass()
    {
        var draft = new SvoRayRoutingDraft();
        var settings = Settings();
        settings.RoutingMode = ESvoRayRoutingMode.ProxyListed;
        settings.RuleDomains = [];
        draft.Load(settings);

        var (added, switched) = draft.AddRussiaPreset();

        switched.Should().BeTrue();
        draft.Mode.Should().Be(ESvoRayRoutingMode.BypassListed);
        added.Should().Be(SvoRayRoutingHandler.RussiaPreset.Count);

        var (again, switchedAgain) = draft.AddRussiaPreset();
        again.Should().Be(0);
        switchedAgain.Should().BeFalse();
    }

    [Test]
    public void AddRussiaPreset_ShouldSwitchADraftWithTheListOffToBypass()
    {
        var draft = new SvoRayRoutingDraft();
        var settings = Settings();
        settings.RoutingMode = ESvoRayRoutingMode.ListOff;
        draft.Load(settings);

        var (_, switched) = draft.AddRussiaPreset();

        switched.Should().BeTrue("the preset would do nothing with the list switched off");
        draft.Mode.Should().Be(ESvoRayRoutingMode.BypassListed);
    }

    /// <summary>
    /// Switching the list off and back keeps it: every mode round-trips through the settings,
    /// and the domains are the same whichever mode they were saved in.
    /// </summary>
    [Test]
    public void SwitchingTheListOffAndBack_ShouldRoundTripAndKeepTheList()
    {
        var settings = Settings();
        var draft = new SvoRayRoutingDraft();
        draft.Load(settings);

        foreach (var mode in new[] { ESvoRayRoutingMode.ListOff, ESvoRayRoutingMode.ProxyListed, ESvoRayRoutingMode.ListOff, ESvoRayRoutingMode.BypassListed })
        {
            draft.Mode = mode;
            draft.ApplyTo(settings);
            draft.Load(settings);

            draft.Mode.Should().Be(mode);
            draft.HasChanges.Should().BeFalse();
            settings.RuleDomains.Should().Equal("example.com", "example.org");
        }
    }

    /// <summary>The value an older SvoRay finds in the config: a number it never crashes on.</summary>
    [Test]
    public void ListOff_ShouldBeStoredAsANewNumber_AndReadBack()
    {
        var json = JsonUtils.Serialize(new SvoRayItem { RoutingMode = ESvoRayRoutingMode.ListOff });

        json.Should().Contain("\"RoutingMode\": 2");
        JsonUtils.Deserialize<SvoRayItem>(json)!.RoutingMode.Should().Be(ESvoRayRoutingMode.ListOff);
        ((int)ESvoRayRoutingMode.BypassListed).Should().Be(0);
        ((int)ESvoRayRoutingMode.ProxyListed).Should().Be(1);
    }

    [Test]
    public void ClearDomains_ShouldEmptyTheList_AsOneUnsavedEdit()
    {
        var settings = Settings();
        var draft = new SvoRayRoutingDraft();
        draft.Load(settings);
        var raised = 0;
        draft.Changed += (_, _) => raised++;

        draft.ClearDomains().Should().Be(2);

        draft.Domains.Should().BeEmpty();
        draft.HasChanges.Should().BeTrue();
        raised.Should().Be(1);
        settings.RuleDomains.Should().Equal(["example.com", "example.org"], "nothing is saved until the save bar");

        draft.ApplyTo(settings);
        settings.RuleDomains.Should().BeEmpty();
        draft.ClearDomains().Should().Be(0);
        raised.Should().Be(1, "an empty list has nothing to clear");
    }

    [Test]
    public void TryAddGameFolder_ShouldKeepOnlyUsableFolders_Once()
    {
        var game = Directory.CreateTempSubdirectory("svoray-draft-").FullName;
        try
        {
            var draft = new SvoRayRoutingDraft();
            draft.Load(new SvoRayItem());

            draft.TryAddGameFolder(Path.Combine(game, "missing")).Should().Be(ESvoRayGameFolderAdd.Missing);
            draft.TryAddGameFolder(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).Should().Be(ESvoRayGameFolderAdd.TooBroad);
            draft.TryAddGameFolder(AppContext.BaseDirectory).Should().Be(ESvoRayGameFolderAdd.SvoRay);

            draft.TryAddGameFolder(game).Should().Be(ESvoRayGameFolderAdd.Added);
            draft.TryAddGameFolder(game.ToUpperInvariant()).Should().Be(ESvoRayGameFolderAdd.AlreadyListed);
            draft.GameFolders.Should().ContainSingle();
            draft.HasChanges.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(game, true);
        }
    }

    [Test]
    public void TheRoutingPageSettings_ShouldBeInTheCatalog_AtTheirLevel()
    {
        string Key(string item, string property) => SvoRaySettingsCatalog.KeyOf(item, property);

        foreach (var property in new[] { nameof(SvoRayItem.UseServerRouting), nameof(SvoRayItem.BypassTorrents), nameof(SvoRayItem.RoutingMode), nameof(SvoRayItem.RuleDomains), nameof(SvoRayItem.CustomGameFolders) })
        {
            var setting = SvoRaySettingsCatalog.Get(Key(nameof(Config.SvoRayItem), property));
            setting.Level.Should().Be(ESvoRaySettingLevel.Basic, property);
            setting.IsEditable.Should().BeTrue(property);
        }
        foreach (var property in new[] { nameof(RoutingBasicItem.DomainStrategy), nameof(RoutingBasicItem.DomainStrategy4Singbox) })
        {
            var setting = SvoRaySettingsCatalog.Get(Key(nameof(Config.RoutingBasicItem), property));
            setting.Level.Should().Be(ESvoRaySettingLevel.Expert, property);
            setting.IsEditable.Should().BeTrue(property);
        }
    }
}
