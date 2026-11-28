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

        draft.AddDomains(["new.example"]);
        draft.Mode = ESvoRayRoutingMode.ProxyListed;
        raised.Should().Be(3);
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
        draft.AddDomains(["new.example"]);

        draft.ApplyTo(settings);

        settings.RoutingMode.Should().Be(ESvoRayRoutingMode.ProxyListed);
        settings.UseServerRouting.Should().BeFalse();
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

        foreach (var property in new[] { nameof(SvoRayItem.UseServerRouting), nameof(SvoRayItem.RoutingMode), nameof(SvoRayItem.RuleDomains), nameof(SvoRayItem.CustomGameFolders) })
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
