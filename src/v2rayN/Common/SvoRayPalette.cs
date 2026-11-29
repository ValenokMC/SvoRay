using System.Windows.Media;

namespace v2rayN.Common;

/// <summary>
/// SvoRay's brushes, in one place for XAML (<c>{x:Static common:SvoRayPalette.Accent}</c>) and code
/// alike. Graphite surfaces and a single mint accent: the accent means "on" - connected, a switch
/// turned on - and nothing else, so it never has to compete with decoration.
/// </summary>
/// <remarks>
/// Each brush is one shared instance whose colour is bound to <see cref="SvoRayAdaptivePalette.Current"/>,
/// so the whole window - styles, templates, and brushes code hands out - recolours in place when
/// the theme or the accent changes, with no restart and no re-styling. A bound brush cannot be
/// frozen; it changes only on a theme or accent switch, never while the window animates.
/// The brushes belong to the UI thread, which is the first to touch this class (App start-up).
/// </remarks>
public static class SvoRayPalette
{
    /// <summary>The dark theme's background and surface, which the light theme replaces.</summary>
    public static Color BackgroundColor => SvoRayAdaptivePalette.Current.Background;
    public static Color SurfaceColor => SvoRayAdaptivePalette.Current.Surface;
    public static Color FrameColor => SvoRayAdaptivePalette.Current.Frame;

    /// <summary>SvoRay's own accent, the mint the app has until the user picks another colour.</summary>
    public static readonly Color AccentColor = SvoRayColorSet.Dark.Accent;

    /// <summary>Window background.</summary>
    public static readonly SolidColorBrush Background = Make(nameof(SvoRayColorSet.Background));

    /// <summary>The window's frame: title bar, navigation rail and panel.</summary>
    public static readonly SolidColorBrush Frame = Make(nameof(SvoRayColorSet.Frame));

    /// <summary>Rows, fields and cards.</summary>
    public static readonly SolidColorBrush Surface = Make(nameof(SvoRayColorSet.Surface));
    public static readonly SolidColorBrush SurfaceHover = Make(nameof(SvoRayColorSet.SurfaceHover));
    public static readonly SolidColorBrush SurfacePressed = Make(nameof(SvoRayColorSet.SurfacePressed));

    public static readonly SolidColorBrush Border = Make(nameof(SvoRayColorSet.Border));
    public static readonly SolidColorBrush BorderStrong = Make(nameof(SvoRayColorSet.BorderStrong));

    public static readonly SolidColorBrush Text = Make(nameof(SvoRayColorSet.Text));
    public static readonly SolidColorBrush TextSecondary = Make(nameof(SvoRayColorSet.TextSecondary));
    public static readonly SolidColorBrush TextMuted = Make(nameof(SvoRayColorSet.TextMuted));

    public static readonly SolidColorBrush Accent = Make(nameof(SvoRayColorSet.Accent));
    public static readonly SolidColorBrush AccentHover = Make(nameof(SvoRayColorSet.AccentHover));
    /// <summary>Accent-tinted surface behind an "on" element.</summary>
    public static readonly SolidColorBrush AccentSurface = Make(nameof(SvoRayColorSet.AccentSurface));
    public static readonly SolidColorBrush AccentBorder = Make(nameof(SvoRayColorSet.AccentBorder));
    /// <summary>Text on an accent fill.</summary>
    public static readonly SolidColorBrush OnAccent = Make(nameof(SvoRayColorSet.OnAccent));

    public static readonly SolidColorBrush Warning = Make(nameof(SvoRayColorSet.Warning));
    public static readonly SolidColorBrush WarningSurface = Make(nameof(SvoRayColorSet.WarningSurface));
    public static readonly SolidColorBrush Danger = Make(nameof(SvoRayColorSet.Danger));
    public static readonly SolidColorBrush DangerSurface = Make(nameof(SvoRayColorSet.DangerSurface));
    /// <summary>Text on a danger fill.</summary>
    public static readonly SolidColorBrush OnDanger = Make(nameof(SvoRayColorSet.OnDanger));

    /// <summary>Switch track when off.</summary>
    public static readonly SolidColorBrush Track = Make(nameof(SvoRayColorSet.Track));

    /// <summary>Switch knob when off (on, it is <see cref="OnAccent"/>).</summary>
    public static readonly SolidColorBrush Knob = Make(nameof(SvoRayColorSet.Knob));

    /// <summary>Colour for a measured delay: quick, usable, slow.</summary>
    public static SolidColorBrush ForDelay(int milliseconds) => milliseconds switch
    {
        < 150 => Accent,
        < 400 => Warning,
        _ => Danger
    };

    private static SolidColorBrush Make(string colour)
    {
        var brush = new SolidColorBrush(SvoRayColorSet.Dark.Get(colour));
        BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty, new Binding(colour)
        {
            Source = SvoRayAdaptivePalette.Current,
            Mode = BindingMode.OneWay,
        });
        return brush;
    }
}
