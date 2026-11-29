namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The theme as the selectors write it: "Default" ("") is a choice of its own, a selector without
/// a selection (null) is none, and the default follows Windows like FollowSystem.
/// </summary>
public class SvoRayThemeValueTests
{
    [Test]
    public void ToSave_ShouldNotOverwriteAThemeMissingFromTheListWhenTheSelectorGivesNull()
    {
        SvoRayThemeValue.ToSave(null, "Aquatic").Should().BeNull();
        SvoRayThemeValue.ToSave(null, "Dark").Should().BeNull();
        SvoRayThemeValue.ToSave(null, null).Should().BeNull();
    }

    [Test]
    public void ToSave_ShouldWriteTheDefaultOnlyWhenItIsPicked()
    {
        SvoRayThemeValue.ToSave(string.Empty, "Aquatic").Should().Be(string.Empty);
        SvoRayThemeValue.ToSave(string.Empty, "Dark").Should().Be(string.Empty);
    }

    [Test]
    public void ToSave_ShouldWriteNothingForTheStoredValue()
    {
        // Null and "" stored are the same default: an untouched config is not written.
        SvoRayThemeValue.ToSave(string.Empty, null).Should().BeNull();
        SvoRayThemeValue.ToSave(string.Empty, string.Empty).Should().BeNull();
        SvoRayThemeValue.ToSave("Dark", "Dark").Should().BeNull();
    }

    [Test]
    public void ToSave_ShouldWriteAnotherTheme()
    {
        SvoRayThemeValue.ToSave("Light", null).Should().Be("Light");
        SvoRayThemeValue.ToSave("FollowSystem", "Aquatic").Should().Be("FollowSystem");
    }

    [Test]
    [Arguments(null, true)]
    [Arguments("", true)]
    [Arguments("FollowSystem", true)]
    [Arguments("Dark", false)]
    [Arguments("Light", false)]
    [Arguments("Aquatic", false)]
    public void FollowsSystem_ShouldHoldForTheDefaultAndFollowSystem(string? theme, bool follows)
    {
        SvoRayThemeValue.FollowsSystem(theme).Should().Be(follows);
    }

    [Test]
    public void Shown_ShouldBeOneChoiceForEveryThemeThatFollowsWindows()
    {
        // The selector has one "As in Windows" choice, "", for the default and FollowSystem alike.
        SvoRayThemeValue.Shown(null).Should().BeEmpty();
        SvoRayThemeValue.Shown(string.Empty).Should().BeEmpty();
        SvoRayThemeValue.Shown("FollowSystem").Should().BeEmpty();
        SvoRayThemeValue.Shown("Light").Should().Be("Light");
        SvoRayThemeValue.Shown("Aquatic").Should().Be("Aquatic");
    }

    [Test]
    public void Shown_ShouldWriteTheDefaultWhenAsInWindowsIsPickedOverFollowSystem()
    {
        // Both follow Windows, so the write changes nothing the user sees; an untouched default writes nothing.
        SvoRayThemeValue.ToSave(SvoRayThemeValue.Shown("FollowSystem"), "FollowSystem").Should().Be(string.Empty);
        SvoRayThemeValue.ToSave(SvoRayThemeValue.Shown(null), null).Should().BeNull();
    }
}
