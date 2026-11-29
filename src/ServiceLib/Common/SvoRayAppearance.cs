namespace ServiceLib.Common;

/// <summary>An sRGB colour without alpha, for the colour arithmetic of SvoRay's themes.</summary>
public readonly record struct SvoRayRgb(byte R, byte G, byte B)
{
    public static readonly SvoRayRgb White = new(0xFF, 0xFF, 0xFF);
    public static readonly SvoRayRgb Black = new(0x00, 0x00, 0x00);

    /// <summary>WCAG relative luminance, 0 for black to 1 for white.</summary>
    public double Luminance => (0.2126 * Linear(R)) + (0.7152 * Linear(G)) + (0.0722 * Linear(B));

    /// <summary>WCAG contrast ratio of two colours, 1 to 21.</summary>
    public static double Contrast(SvoRayRgb a, SvoRayRgb b)
    {
        var (light, dark) = a.Luminance >= b.Luminance ? (a.Luminance, b.Luminance) : (b.Luminance, a.Luminance);
        return (light + 0.05) / (dark + 0.05);
    }

    /// <summary>This colour with <paramref name="amount"/> (0 to 1) of <paramref name="other"/> mixed in.</summary>
    public SvoRayRgb Mix(SvoRayRgb other, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return new(Blend(R, other.R), Blend(G, other.G), Blend(B, other.B));

        byte Blend(byte from, byte to) => (byte)Math.Round(from + ((to - from) * amount));
    }

    private static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}

/// <summary>The accent and the colours SvoRay draws around it.</summary>
/// <param name="Accent">"On": a switch turned on, connected, the selected page.</param>
/// <param name="AccentHover">The accent under the mouse.</param>
/// <param name="AccentSurface">An accent-tinted surface behind an "on" element.</param>
/// <param name="AccentBorder">The border of an "on" card.</param>
/// <param name="OnAccent">Text and icons on an accent fill.</param>
public sealed record SvoRayAccentSet(
    SvoRayRgb Accent,
    SvoRayRgb AccentHover,
    SvoRayRgb AccentSurface,
    SvoRayRgb AccentBorder,
    SvoRayRgb OnAccent)
{
    /// <summary>
    /// What the accent needs to stand out from SvoRay's surfaces: an accent text or icon on a
    /// card, and the track of a switch turned on.
    /// </summary>
    public const double MinContrast = 3.0;

    /// <summary>
    /// The set for an accent the user picked (one of v2rayN's colours). The colour is lightened
    /// on a dark theme, or darkened on a light one, until it keeps <see cref="MinContrast"/>
    /// against the cards: yellow on white or indigo on graphite would otherwise all but vanish.
    /// </summary>
    /// <param name="picked">The colour picked.</param>
    /// <param name="surface">The cards' colour (SvoRayPalette.Surface).</param>
    /// <param name="dark">Whether the theme is dark.</param>
    /// <param name="darkText">The theme's darkest colour, for text on a light accent.</param>
    public static SvoRayAccentSet Derive(SvoRayRgb picked, SvoRayRgb surface, bool dark, SvoRayRgb darkText)
    {
        var toward = dark ? SvoRayRgb.White : SvoRayRgb.Black;
        var accent = picked;
        for (var step = 1; step <= 20 && SvoRayRgb.Contrast(accent, surface) < MinContrast; step++)
        {
            accent = picked.Mix(toward, step * 0.05);
        }

        var hover = dark ? accent.Mix(SvoRayRgb.White, 0.15) : accent.Mix(SvoRayRgb.Black, 0.12);
        // White text on the accent wherever it reads; the theme's darkest colour on a light one.
        var onAccent = SvoRayRgb.Contrast(SvoRayRgb.White, accent) >= MinContrast ? SvoRayRgb.White : darkText;
        return new(accent, hover, surface.Mix(accent, 0.10), surface.Mix(accent, 0.40), onAccent);
    }
}

/// <summary>
/// The font size setting (UIItem.CurrentFontSize) for SvoRay's window. v2rayN's window takes the
/// number as its text size; SvoRay's window, whose text comes in several sizes (titles, rows,
/// captions), scales all of them by the ratio of the number to v2rayN's default size.
/// </summary>
public static class SvoRayFontScale
{
    /// <summary>v2rayN's default size (App.xaml: StdFontSize), which a stored 0 means.</summary>
    public const int DefaultSize = 12;

    /// <summary>The smallest and largest size the window still lays out well.</summary>
    public const int MinSize = 10;
    public const int MaxSize = 16;

    /// <summary>The sizes the App page offers, after "Default".</summary>
    public static IReadOnlyList<int> Sizes { get; } = Enumerable.Range(MinSize, MaxSize - MinSize + 1).ToList();

    /// <summary>
    /// How much bigger than designed the window's text is drawn: 1 for the default (0, or any
    /// size v2rayN's own "minimum" check treats as unset). A size beyond the range, picked in
    /// v2rayN's window, is drawn as the nearest end of it.
    /// </summary>
    public static double For(int size)
    {
        if (size < Global.MinFontSize)
        {
            return 1;
        }
        return (double)Math.Clamp(size, MinSize, MaxSize) / DefaultSize;
    }
}

/// <summary>
/// The names of v2rayN's accent colours (MaterialDesign's swatches, named "yellow", "deeppurple",
/// "bluegrey") in the interface language. The stored value stays the swatch's own name.
/// </summary>
public static class SvoRayAccentName
{
    /// <summary>Every swatch MaterialDesign has, as the ResUI key names it.</summary>
    private static readonly string[] Known =
    [
        "Red", "Pink", "Purple", "DeepPurple", "Indigo", "Blue", "LightBlue", "Cyan", "Teal", "Green",
        "LightGreen", "Lime", "Yellow", "Amber", "Orange", "DeepOrange", "Brown", "Grey", "BlueGrey",
    ];

    private static readonly Dictionary<string, string> KeyByName =
        Known.ToDictionary(name => name.ToLowerInvariant(), name => "SvoRayAccent" + name);

    /// <summary>The ResUI key of a swatch's name ("SvoRayAccentDeepPurple"), or null for one unknown.</summary>
    public static string? KeyOf(string? swatchName)
        => swatchName is null ? null : KeyByName.GetValueOrDefault(string.Concat(swatchName.Where(char.IsLetterOrDigit)).ToLowerInvariant());

    /// <summary>
    /// Whether two names are the same swatch, however each is spelt ("Yellow" stored by another
    /// build, "yellow" from MaterialDesign).
    /// </summary>
    public static bool Same(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
        {
            return false;
        }
        return KeyOf(a) is { } key ? key == KeyOf(b) : string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The translated name; a swatch without one keeps its own name, capitalised.</summary>
    public static string Label(string? swatchName)
    {
        if (string.IsNullOrEmpty(swatchName))
        {
            return string.Empty;
        }
        if (KeyOf(swatchName) is { } key && ResUI.ResourceManager.GetString(key, ResUI.Culture) is { Length: > 0 } label)
        {
            return label;
        }
        return char.ToUpperInvariant(swatchName[0]) + swatchName[1..];
    }
}
