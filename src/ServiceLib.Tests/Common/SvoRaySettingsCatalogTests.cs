using System.Collections;
using System.Reflection;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRaySettingsCatalogTests
{
    [Test]
    public void WrittenOnConnect_ShouldMatchWhatPrepareAsyncWrites()
    {
        // PrepareAsync lives in the WPF app, which this project cannot reference, so its source is
        // read instead: every "config.Item.Property = ..." in its body. The helpers it calls keep
        // bookkeeping of their own (the routing profile id, the suspended adapter), not settings a
        // page shows, and are not part of this list.
        var source = File.ReadAllText(FindRepoFile("src", "v2rayN", "Manager", "SvoRayService.cs"));
        var body = MethodBody(source, "public static async Task PrepareAsync(Config config)");

        var written = Regex.Matches(body, @"\bconfig\.(\w+)\.(\w+)\s*=(?!=)")
            .Select(match => SvoRaySettingsCatalog.KeyOf(match.Groups[1].Value, match.Groups[2].Value))
            .Distinct()
            .ToList();

        written.Should().NotBeEmpty();
        written.Should().BeEquivalentTo(SvoRaySettingsCatalog.WrittenOnConnect,
            "every field PrepareAsync writes must be listed as set by SvoRay, and nothing else");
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

    /// <summary>The text between the braces of the method that starts with the signature.</summary>
    private static string MethodBody(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidOperationException($"'{signature}' not found; update this test with the method.");
        }
        var open = source.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            depth += source[i] switch { '{' => 1, '}' => -1, _ => 0 };
            if (depth == 0)
            {
                return source[(open + 1)..i];
            }
        }
        throw new InvalidOperationException($"The body of '{signature}' does not close.");
    }

    [Test]
    public void EveryKey_ShouldNameARealConfigProperty()
    {
        foreach (var setting in SvoRaySettingsCatalog.All)
        {
            var parts = setting.Key.Split('.');
            parts.Should().HaveCount(2, $"{setting.Key} must be Item.Property");

            var item = typeof(Config).GetProperty(parts[0], BindingFlags.Public | BindingFlags.Instance);
            item.Should().NotBeNull($"{setting.Key}: Config has no {parts[0]}");

            // A list of items (Inbound) names a property of its element.
            var itemType = item!.PropertyType;
            if (itemType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(itemType) && itemType.IsGenericType)
            {
                itemType = itemType.GetGenericArguments()[0];
            }
            itemType.GetProperty(parts[1], BindingFlags.Public | BindingFlags.Instance)
                .Should().NotBeNull($"{setting.Key}: {itemType.Name} has no {parts[1]}");
        }
    }

    [Test]
    public void Keys_ShouldBeUnique()
    {
        SvoRaySettingsCatalog.All.Select(setting => setting.Key).Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void EveryFieldWrittenOnConnect_ShouldBeReadOnly()
    {
        // An editable field PrepareAsync rewrites would lose the user's change at the next connect.
        foreach (var key in SvoRaySettingsCatalog.WrittenOnConnect)
        {
            SvoRaySettingsCatalog.TryGet(key, out var setting).Should().BeTrue($"{key} is written on connect and must be listed");
            setting.SetBySvoRay.Should().BeTrue($"{key} is written on connect");
            setting.IsEditable.Should().BeFalse();
            SvoRaySettingsCatalog.IsReadOnly(key).Should().BeTrue();
        }
    }

    [Test]
    public void OnlyFieldsWrittenOnConnect_ShouldBeSetBySvoRay()
    {
        // The other way round: a field marked "set by SvoRay" that nothing sets would be locked for no reason.
        SvoRaySettingsCatalog.All.Where(setting => setting.SetBySvoRay)
            .Select(setting => setting.Key)
            .Should().BeEquivalentTo(SvoRaySettingsCatalog.WrittenOnConnect);
    }

    [Test]
    public void TunStackAndDns_ShouldBeSetBySvoRay()
    {
        SvoRaySettingsCatalog.IsReadOnly(SvoRaySettingsCatalog.KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.Stack))).Should().BeTrue();
        SvoRaySettingsCatalog.IsReadOnly(SvoRaySettingsCatalog.KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.Mtu))).Should().BeTrue();
        SvoRaySettingsCatalog.IsReadOnly(SvoRaySettingsCatalog.KeyOf(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.RemoteDNS))).Should().BeTrue();
        SvoRaySettingsCatalog.IsReadOnly(SvoRaySettingsCatalog.KeyOf(nameof(Config.TunModeItem), nameof(TunModeItem.IcmpRouting))).Should().BeFalse();
    }

    [Test]
    public void ExpertSettings_ShouldShowOnlyWithTheSwitch()
    {
        var expert = SvoRaySettingsCatalog.Get(nameof(Config.TunModeItem), nameof(TunModeItem.IcmpRouting));
        expert.Level.Should().Be(ESvoRaySettingLevel.Expert);
        expert.IsVisible(showExpert: false).Should().BeFalse();
        expert.IsVisible(showExpert: true).Should().BeTrue();

        var basic = SvoRaySettingsCatalog.Get(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.EnableFragment));
        basic.Level.Should().Be(ESvoRaySettingLevel.Basic);
        basic.IsVisible(showExpert: false).Should().BeTrue();
        basic.IsVisible(showExpert: true).Should().BeTrue();
    }

    [Test]
    public void TheExpertSwitchItself_ShouldBeBasic()
    {
        // Otherwise nobody could ever switch it on.
        var key = SvoRaySettingsCatalog.KeyOf(nameof(Config.SvoRayItem), nameof(SvoRayItem.ShowExpertSettings));
        SvoRaySettingsCatalog.IsVisible(key, showExpert: false).Should().BeTrue();
        SvoRaySettingsCatalog.IsReadOnly(key).Should().BeFalse();
    }

    [Test]
    public void ExpertSettingsAndPin_ShouldBeOffForANewConfig()
    {
        var item = new SvoRayItem();

        item.ShowExpertSettings.Should().BeFalse();
        item.NavigationPinned.Should().BeFalse();
    }

    [Test]
    public void AnUnlistedKey_ShouldThrow()
    {
        var act = () => SvoRaySettingsCatalog.Get("TunModeItem.NoSuchSetting");

        act.Should().Throw<KeyNotFoundException>();
        SvoRaySettingsCatalog.TryGet("TunModeItem.NoSuchSetting", out _).Should().BeFalse();
    }
}
