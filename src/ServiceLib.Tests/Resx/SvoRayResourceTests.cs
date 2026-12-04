using System.Collections;
using System.Globalization;
using ServiceLib.Resx;

namespace ServiceLib.Tests.Resx;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

[NotInParallel(nameof(SvoRayResourceTests))]
public class SvoRayResourceTests
{
    [Test]
    public void EverySvoRayResource_ShouldHaveEnglishAndRussianValues()
    {
        var neutral = ResUI.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, true, false);
        var russian = ResUI.ResourceManager.GetResourceSet(new CultureInfo("ru"), true, false);

        neutral.Should().NotBeNull();
        russian.Should().NotBeNull();

        var keys = neutral!
            .Cast<DictionaryEntry>()
            .Select(entry => entry.Key.ToString()!)
            .Where(key => key.StartsWith("SvoRay", StringComparison.Ordinal))
            .OrderBy(key => key)
            .ToList();

        keys.Should().NotBeEmpty();
        foreach (var key in keys)
        {
            (neutral.GetObject(key) as string).Should().NotBeNullOrWhiteSpace($"neutral resource {key} must be usable");
            (russian!.GetObject(key) as string).Should().NotBeNullOrWhiteSpace($"Russian resource {key} must not fall back to English");
            typeof(ResUI).GetProperty(key).Should().NotBeNull($"{key} must be available to XAML and C#");
        }
    }

    [Test]
    [Arguments("SvoRayAutoOn")]
    [Arguments("SvoRayAutoOff")]
    [Arguments("SvoRayAutoTurnedOffManual")]
    [Arguments("SvoRayAutoNoneAnswered")]
    [Arguments("SvoRayAutoFailed")]
    public void AutoServerNotices_ShouldFitTheTitleBar(string key)
    {
        // The title bar's notice pill has room for about 40 characters at the default width.
        foreach (var culture in new[] { CultureInfo.InvariantCulture, new CultureInfo("ru") })
        {
            ResUI.ResourceManager.GetString(key, culture)!.Length.Should().BeLessThanOrEqualTo(42, $"{key} ({culture.Name})");
        }
    }

    [Test]
    [Arguments("SvoRayKillSwitchTip")]
    [Arguments("SvoRayKillSwitchFailed")]
    [Arguments("SvoRayKillSwitchStale")]
    [Arguments("SvoRayKillSwitchWorksAgain")]
    [Arguments("SvoRayKillSwitchProblemTitle")]
    [Arguments("SvoRayKillSwitchNotConnected")]
    [Arguments("SvoRayKillSwitchFailedSuffix")]
    [Arguments("SvoRayKillSwitchStaleSuffix")]
    [Arguments("SvoRayConnectWithoutKillSwitch")]
    [Arguments("SvoRayConnectWithoutKillSwitchTip")]
    [Arguments("SvoRayTrayKillSwitchFailed")]
    [Arguments("SvoRayUpdateDetails")]
    public void KillSwitchTexts_ShouldExistInEnglishAndRussian(string key)
    {
        var english = ResUI.ResourceManager.GetString(key, CultureInfo.InvariantCulture);
        var russian = ResUI.ResourceManager.GetString(key, new CultureInfo("ru"));

        english.Should().NotBeNullOrWhiteSpace(key);
        russian.Should().NotBeNullOrWhiteSpace(key);
        russian.Should().NotBe(english, $"{key} must be translated, not fall back to English");
        typeof(ResUI).GetProperty(key).Should().NotBeNull($"{key} must be available to XAML and C#");
    }

    [Test]
    public void KillSwitchTip_ShouldNotPromiseThatNothingLeaks()
    {
        var english = ResUI.ResourceManager.GetString("SvoRayKillSwitchTip", CultureInfo.InvariantCulture)!;
        var russian = ResUI.ResourceManager.GetString("SvoRayKillSwitchTip", new CultureInfo("ru"))!;

        // The old wording promised that nothing goes out directly, ever; direct routes, SvoRay
        // being closed or updating, a hotspot and virtual machines all prove it wrong.
        english.Should().NotContainEquivalentOf("nothing goes out");
        english.Should().NotContainEquivalentOf("nothing will leak");
        russian.Should().NotContainEquivalentOf("ничего не уйдёт");
        russian.Should().NotContainEquivalentOf("ничего не утечёт");

        // What it does not cover is said in both languages.
        foreach (var gap in new[] { "direct", "closed", "updating", "hotspot", "virtual machines", "proxy mode", "port forward" })
        {
            english.Should().ContainEquivalentOf(gap);
        }
        foreach (var gap in new[] { "напрямую", "закрыт", "обновляется", "раздачу", "виртуальные машины", "режиме прокси", "проброс портов" })
        {
            russian.Should().ContainEquivalentOf(gap);
        }
    }

    [Test]
    public void UpdateDialog_ShouldSayKillSwitchIsOffDuringInstallation()
    {
        ResUI.ResourceManager.GetString("SvoRayUpdateDetails", CultureInfo.InvariantCulture).Should().Contain("Kill Switch");
        ResUI.ResourceManager.GetString("SvoRayUpdateDetails", new CultureInfo("ru")).Should().Contain("Kill Switch");
    }
}
