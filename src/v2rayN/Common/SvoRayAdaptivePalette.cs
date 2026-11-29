using System.Windows.Media;

namespace v2rayN.Common;

/// <summary>
/// The colours of one SvoRay theme: <see cref="Dark"/>, the graphite-and-mint look SvoRay was
/// drawn in, and <see cref="Light"/>, the same palette on light surfaces.
/// </summary>
public sealed record SvoRayColorSet
{
    /// <summary>Window background.</summary>
    public Color Background { get; init; }

    /// <summary>
    /// The window's frame: title bar, navigation rail and panel. The same as
    /// <see cref="Surface"/> in the dark theme, a step darker than the page in the light one.
    /// </summary>
    public Color Frame { get; init; }

    /// <summary>Rows, fields, cards and the tab strip.</summary>
    public Color Surface { get; init; }
    public Color SurfaceHover { get; init; }
    public Color SurfacePressed { get; init; }

    public Color Border { get; init; }
    public Color BorderStrong { get; init; }

    public Color Text { get; init; }
    public Color TextSecondary { get; init; }
    public Color TextMuted { get; init; }

    public Color Accent { get; init; }
    public Color AccentHover { get; init; }
    public Color AccentSurface { get; init; }
    public Color AccentBorder { get; init; }
    public Color OnAccent { get; init; }

    public Color Warning { get; init; }
    public Color WarningSurface { get; init; }
    public Color Danger { get; init; }
    public Color DangerSurface { get; init; }

    /// <summary>Text on a <see cref="Danger"/> fill (a destructive button under the mouse).</summary>
    public Color OnDanger { get; init; }

    /// <summary>Switch track when off.</summary>
    public Color Track { get; init; }

    /// <summary>
    /// Switch knob when off. Light mode's is grey: white on the pale track all but disappears,
    /// and the text colour would read as a hole.
    /// </summary>
    public Color Knob { get; init; }

    /// <summary>
    /// The tiles of servers without a flag (SvoRayServerTile): full colour like the flags beside
    /// them, each with a white symbol at 3:1 contrast or better. WireGuard and WARP are a warm
    /// orange, FreeTurn, which rides on VK calls, a call blue, and any other server a grey teal
    /// of SvoRay's own. A shade deeper on light surfaces, so the tile keeps its edge on white.
    /// </summary>
    public Color ServerTileWireGuard { get; init; }
    public Color ServerTileFreeTurn { get; init; }
    public Color ServerTileOther { get; init; }
    public Color ServerTileGlyph { get; init; }

    public static SvoRayColorSet Dark { get; } = new()
    {
        Background = Rgb(0x0F, 0x11, 0x15),
        Frame = Rgb(0x17, 0x1A, 0x20),
        Surface = Rgb(0x17, 0x1A, 0x20),
        SurfaceHover = Rgb(0x1E, 0x22, 0x2A),
        SurfacePressed = Rgb(0x24, 0x29, 0x32),
        Border = Rgb(0x26, 0x2A, 0x33),
        BorderStrong = Rgb(0x36, 0x3B, 0x47),
        Text = Rgb(0xE7, 0xE9, 0xEE),
        TextSecondary = Rgb(0x9A, 0xA0, 0xAD),
        TextMuted = Rgb(0x6B, 0x71, 0x80),
        Accent = Rgb(0x3D, 0xDC, 0x97),
        AccentHover = Rgb(0x5A, 0xE6, 0xAA),
        AccentSurface = Rgb(0x13, 0x24, 0x1D),
        AccentBorder = Rgb(0x2E, 0x6B, 0x52),
        OnAccent = Rgb(0x0F, 0x11, 0x15),
        Warning = Rgb(0xE0, 0xA3, 0x3A),
        WarningSurface = Rgb(0x2A, 0x21, 0x12),
        Danger = Rgb(0xE5, 0x53, 0x4B),
        DangerSurface = Rgb(0x2B, 0x15, 0x15),
        OnDanger = Rgb(0xE7, 0xE9, 0xEE),
        Track = Rgb(0x2B, 0x30, 0x3A),
        Knob = Rgb(0xE7, 0xE9, 0xEE),
        ServerTileWireGuard = Rgb(0xD9, 0x70, 0x2A),
        ServerTileFreeTurn = Rgb(0x2F, 0x7D, 0xE1),
        ServerTileOther = Rgb(0x4A, 0x74, 0x70),
        ServerTileGlyph = Rgb(0xFF, 0xFF, 0xFF),
    };

    /// <summary>
    /// Soft light: no white sheets. The page is a light grey, cards a step lighter, the frame
    /// (title bar and rail) a step darker; text is near-black, not black. Text and the accent
    /// keep at least 4.5:1 on the cards and 4:1 on the page; the green is deep enough not to glow.
    /// </summary>
    public static SvoRayColorSet Light { get; } = new()
    {
        Background = Rgb(0xEC, 0xEE, 0xF1),
        Frame = Rgb(0xE3, 0xE6, 0xEA),
        Surface = Rgb(0xF6, 0xF7, 0xF9),
        SurfaceHover = Rgb(0xEB, 0xED, 0xF0),
        SurfacePressed = Rgb(0xE1, 0xE4, 0xE8),
        Border = Rgb(0xD5, 0xD9, 0xDF),
        BorderStrong = Rgb(0xC2, 0xC7, 0xCF),
        Text = Rgb(0x1F, 0x23, 0x28),
        TextSecondary = Rgb(0x59, 0x61, 0x6B),
        TextMuted = Rgb(0x5F, 0x67, 0x70),
        Accent = Rgb(0x11, 0x7A, 0x4B),
        AccentHover = Rgb(0x0D, 0x68, 0x40),
        AccentSurface = Rgb(0xDC, 0xEE, 0xE5),
        AccentBorder = Rgb(0x9B, 0xC7, 0xB5),
        OnAccent = Rgb(0xFF, 0xFF, 0xFF),
        Warning = Rgb(0x9A, 0x5B, 0x00),
        WarningSurface = Rgb(0xF5, 0xEA, 0xD6),
        Danger = Rgb(0xB8, 0x35, 0x2E),
        DangerSurface = Rgb(0xF5, 0xE2, 0xE0),
        OnDanger = Rgb(0xFF, 0xFF, 0xFF),
        Track = Rgb(0xCD, 0xD2, 0xD9),
        Knob = Rgb(0x6E, 0x76, 0x81),
        ServerTileWireGuard = Rgb(0xC2, 0x5F, 0x1C),
        ServerTileFreeTurn = Rgb(0x1F, 0x6A, 0xD0),
        ServerTileOther = Rgb(0x3E, 0x67, 0x63),
        ServerTileGlyph = Rgb(0xFF, 0xFF, 0xFF),
    };

    /// <summary>This theme with an accent the user picked in place of SvoRay's mint.</summary>
    public SvoRayColorSet WithAccent(Color picked, bool isDark)
    {
        var set = SvoRayAccentSet.Derive(ToRgb(picked), ToRgb(Surface), isDark, ToRgb(isDark ? Background : Text));
        return this with
        {
            Accent = ToColor(set.Accent),
            AccentHover = ToColor(set.AccentHover),
            AccentSurface = ToColor(set.AccentSurface),
            AccentBorder = ToColor(set.AccentBorder),
            OnAccent = ToColor(set.OnAccent),
        };
    }

    /// <summary>A colour by its property name, for the brushes that bind to it.</summary>
    public Color Get(string name)
        => typeof(SvoRayColorSet).GetProperty(name)?.GetValue(this) is Color color ? color : Colors.Transparent;

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    private static SvoRayRgb ToRgb(Color color) => new(color.R, color.G, color.B);

    private static Color ToColor(SvoRayRgb rgb) => Color.FromRgb(rgb.R, rgb.G, rgb.B);
}

/// <summary>
/// The colours SvoRay's window is drawn in right now: the theme the user picked (Light, Dark, or
/// Windows' own for "Default") with the accent they picked. Every SvoRayPalette brush and every
/// "SvoRay.Brush.*" resource of the advanced interface binds its colour to <see cref="Current"/>.
/// </summary>
/// <remarks>
/// ThemeSettingViewModel calls <see cref="SetDark"/> whenever the base theme changes and
/// <see cref="SetAccent"/> whenever the accent does; one change notification then recolours
/// every bound brush in place.
/// </remarks>
public sealed class SvoRayAdaptivePalette : INotifyPropertyChanged
{
    public static SvoRayAdaptivePalette Current { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>After the colours changed: for what draws itself outside WPF (the title bar).</summary>
    public event EventHandler? Changed;

    private SvoRayColorSet _colors = SvoRayColorSet.Dark;
    private Color? _accent;

    /// <summary>Dark until the theme says otherwise.</summary>
    public bool IsDark { get; private set; } = true;

    /// <summary>SvoRay's own accent in the theme in use: the mint, a shade deeper when light.</summary>
    public Color DefaultAccent => (IsDark ? SvoRayColorSet.Dark : SvoRayColorSet.Light).Accent;

    /// <summary>The colours as a whole.</summary>
    public SvoRayColorSet Colors => _colors;

    public Color Background => _colors.Background;
    public Color Frame => _colors.Frame;
    public Color Surface => _colors.Surface;
    public Color SurfaceHover => _colors.SurfaceHover;
    public Color SurfacePressed => _colors.SurfacePressed;
    public Color Border => _colors.Border;
    public Color BorderStrong => _colors.BorderStrong;
    public Color Text => _colors.Text;
    public Color TextSecondary => _colors.TextSecondary;
    public Color TextMuted => _colors.TextMuted;
    public Color Accent => _colors.Accent;
    public Color AccentHover => _colors.AccentHover;
    public Color AccentSurface => _colors.AccentSurface;
    public Color AccentBorder => _colors.AccentBorder;
    public Color OnAccent => _colors.OnAccent;
    public Color Warning => _colors.Warning;
    public Color WarningSurface => _colors.WarningSurface;
    public Color Danger => _colors.Danger;
    public Color DangerSurface => _colors.DangerSurface;
    public Color OnDanger => _colors.OnDanger;
    public Color Track => _colors.Track;
    public Color Knob => _colors.Knob;

    /// <summary>Switch knob when on: the colour of text on the accent.</summary>
    public Color KnobOn => _colors.OnAccent;

    public Color ServerTileWireGuard => _colors.ServerTileWireGuard;
    public Color ServerTileFreeTurn => _colors.ServerTileFreeTurn;
    public Color ServerTileOther => _colors.ServerTileOther;
    public Color ServerTileGlyph => _colors.ServerTileGlyph;

    public void SetDark(bool isDark)
    {
        if (IsDark == isDark)
        {
            return;
        }
        IsDark = isDark;
        Rebuild();
    }

    /// <summary>The accent the user picked, or null for SvoRay's own mint.</summary>
    public void SetAccent(Color? accent)
    {
        if (_accent == accent)
        {
            return;
        }
        _accent = accent;
        Rebuild();
    }

    private void Rebuild()
    {
        var theme = IsDark ? SvoRayColorSet.Dark : SvoRayColorSet.Light;
        _colors = _accent is { } accent ? theme.WithAccent(accent, IsDark) : theme;
        // An empty name refreshes every binding to this object at once.
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
