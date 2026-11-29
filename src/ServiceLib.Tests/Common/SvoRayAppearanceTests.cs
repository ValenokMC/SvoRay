namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The appearance settings as SvoRay's window applies them: a picked accent stays readable on
/// either theme, the font size scales the window's text within a range it lays out in, and the
/// accent colours have names in the interface language.
/// </summary>
public class SvoRayAppearanceTests
{
    private static readonly SvoRayRgb DarkSurface = new(0x17, 0x1A, 0x20);
    private static readonly SvoRayRgb LightSurface = new(0xF6, 0xF7, 0xF9);
    private static readonly SvoRayRgb DarkText = new(0x0F, 0x11, 0x15);

    /// <summary>MaterialDesign's swatches, the colours the App page offers.</summary>
    private static readonly (string Name, SvoRayRgb Color)[] Swatches =
    [
        ("yellow", new(0xFF, 0xEB, 0x3B)), ("amber", new(0xFF, 0xC1, 0x07)), ("purple", new(0x9C, 0x27, 0xB0)),
        ("lime", new(0xCD, 0xDC, 0x39)), ("lightblue", new(0x03, 0xA9, 0xF4)), ("cyan", new(0x00, 0xBC, 0xD4)),
        ("teal", new(0x00, 0x96, 0x88)), ("indigo", new(0x3F, 0x51, 0xB5)), ("orange", new(0xFF, 0x98, 0x00)),
        ("green", new(0x4C, 0xAF, 0x50)), ("deeporange", new(0xFF, 0x57, 0x22)), ("deeppurple", new(0x67, 0x3A, 0xB7)),
        ("lightgreen", new(0x8B, 0xC3, 0x4A)), ("blue", new(0x21, 0x96, 0xF3)), ("red", new(0xF4, 0x43, 0x36)),
        ("pink", new(0xE9, 0x1E, 0x63)), ("bluegrey", new(0x60, 0x7D, 0x8B)), ("grey", new(0x9E, 0x9E, 0x9E)),
        ("brown", new(0x79, 0x55, 0x48)),
    ];

    [Test]
    public void Contrast_ShouldMatchWcag()
    {
        SvoRayRgb.Contrast(SvoRayRgb.White, SvoRayRgb.Black).Should().BeApproximately(21, 0.01);
        SvoRayRgb.Contrast(SvoRayRgb.Black, SvoRayRgb.White).Should().BeApproximately(21, 0.01);
        SvoRayRgb.Contrast(DarkSurface, DarkSurface).Should().Be(1);
    }

    [Test]
    public void Mix_ShouldGoFromOneColourToTheOther()
    {
        var red = new SvoRayRgb(0xFF, 0, 0);
        red.Mix(SvoRayRgb.Black, 0).Should().Be(red);
        red.Mix(SvoRayRgb.Black, 1).Should().Be(SvoRayRgb.Black);
        red.Mix(SvoRayRgb.Black, 0.5).Should().Be(new SvoRayRgb(0x80, 0, 0));
    }

    [Test]
    public void Derive_ShouldKeepEveryAccentReadableOnBothThemes()
    {
        foreach (var (name, color) in Swatches)
        {
            foreach (var (surface, dark) in new[] { (DarkSurface, true), (LightSurface, false) })
            {
                var set = SvoRayAccentSet.Derive(color, surface, dark, DarkText);
                SvoRayRgb.Contrast(set.Accent, surface).Should().BeGreaterThanOrEqualTo(SvoRayAccentSet.MinContrast, $"{name} on a {(dark ? "dark" : "light")} card");
                SvoRayRgb.Contrast(set.OnAccent, set.Accent).Should().BeGreaterThanOrEqualTo(SvoRayAccentSet.MinContrast, $"text on {name}");
            }
        }
    }

    [Test]
    public void Derive_ShouldLeaveAnAccentThatAlreadyStandsOut()
    {
        var mint = new SvoRayRgb(0x3D, 0xDC, 0x97);
        SvoRayAccentSet.Derive(mint, DarkSurface, true, DarkText).Accent.Should().Be(mint);
        // Light on mint: dark text, as SvoRay's own accent has.
        SvoRayAccentSet.Derive(mint, DarkSurface, true, DarkText).OnAccent.Should().Be(DarkText);
    }

    [Test]
    public void Derive_ShouldTintTheSurfacesTowardTheAccent()
    {
        var blue = new SvoRayRgb(0x21, 0x96, 0xF3);
        var set = SvoRayAccentSet.Derive(blue, LightSurface, false, DarkText);
        set.AccentSurface.Should().NotBe(LightSurface);
        SvoRayRgb.Contrast(set.AccentSurface, LightSurface).Should().BeLessThan(SvoRayRgb.Contrast(set.AccentBorder, LightSurface));
    }

    [Test]
    public void FontScale_ShouldLeaveTheDefaultAsDesigned()
    {
        SvoRayFontScale.For(0).Should().Be(1);
        SvoRayFontScale.For(SvoRayFontScale.DefaultSize).Should().Be(1);
    }

    [Test]
    public void FontScale_ShouldFollowTheSizeWithinTheRange()
    {
        SvoRayFontScale.For(15).Should().Be(15.0 / 12);
        SvoRayFontScale.For(10).Should().Be(10.0 / 12);
        // Sizes v2rayN's window allows beyond SvoRay's range are drawn as its ends.
        SvoRayFontScale.For(20).Should().Be(SvoRayFontScale.For(SvoRayFontScale.MaxSize));
        SvoRayFontScale.For(Global.MinFontSize).Should().Be(SvoRayFontScale.For(SvoRayFontScale.MinSize));
    }

    [Test]
    public void FontScale_ShouldOfferTheRangeOnly()
    {
        SvoRayFontScale.Sizes.Should().StartWith(SvoRayFontScale.MinSize).And.EndWith(SvoRayFontScale.MaxSize);
        SvoRayFontScale.Sizes.Should().Contain(SvoRayFontScale.DefaultSize);
    }

    [Test]
    public void AccentName_ShouldHaveATranslationForEverySwatchInBothLanguages()
    {
        foreach (var (name, _) in Swatches)
        {
            var key = SvoRayAccentName.KeyOf(name);
            key.Should().NotBeNull(name);
            ResUI.ResourceManager.GetString(key!, new System.Globalization.CultureInfo("en")).Should().NotBeNullOrEmpty(name);
            var ru = ResUI.ResourceManager.GetString(key!, new System.Globalization.CultureInfo("ru"));
            ru.Should().NotBeNullOrEmpty(name);
            ru.Should().MatchRegex("^[А-Яа-яЁё -]+$", $"{name} has a Russian name");
        }
    }

    [Test]
    public void AccentName_ShouldReadAnySpellingOfTheSwatch()
    {
        SvoRayAccentName.KeyOf("deeppurple").Should().Be("SvoRayAccentDeepPurple");
        SvoRayAccentName.KeyOf("DeepPurple").Should().Be("SvoRayAccentDeepPurple");
        SvoRayAccentName.KeyOf("Deep Purple").Should().Be("SvoRayAccentDeepPurple");
        SvoRayAccentName.KeyOf("aquatic").Should().BeNull();
    }

    [Test]
    public void AccentName_ShouldMatchAStoredNameHoweverItIsSpelt()
    {
        SvoRayAccentName.Same("Yellow", "yellow").Should().BeTrue();
        SvoRayAccentName.Same("Deep Purple", "deeppurple").Should().BeTrue();
        SvoRayAccentName.Same("Aquatic", "aquatic").Should().BeTrue();
        SvoRayAccentName.Same("yellow", "amber").Should().BeFalse();
        SvoRayAccentName.Same(null, "yellow").Should().BeFalse();
        SvoRayAccentName.Same(string.Empty, string.Empty).Should().BeFalse();
    }

    [Test]
    public void AccentName_ShouldKeepAnUnknownSwatchsOwnName()
    {
        SvoRayAccentName.Label("aquatic").Should().Be("Aquatic");
        SvoRayAccentName.Label(null).Should().BeEmpty();
    }
}
