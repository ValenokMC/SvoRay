using System.Windows.Controls;

namespace v2rayN.Common;

/// <summary>
/// A coloured tile with a white symbol, drawn in place of a country flag for a server whose
/// name has none (<see cref="SvoRayServerIcon"/>): the same 4:3 shape and size as the flag
/// pictures, so a list of flags and tiles lines up and reads with one weight. The look - colour
/// and symbol per kind - is the implicit style in SvoRayTheme.xaml; set the height (and the
/// width at 4:3) where it is used.
/// </summary>
public sealed class SvoRayServerTile : Control
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(ESvoRayServerIcon), typeof(SvoRayServerTile), new PropertyMetadata(ESvoRayServerIcon.Server));

    static SvoRayServerTile()
    {
        FocusableProperty.OverrideMetadata(typeof(SvoRayServerTile), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(SvoRayServerTile), new FrameworkPropertyMetadata(false));
    }

    /// <summary>The kind of server; <see cref="ESvoRayServerIcon.None"/> draws the neutral tile.</summary>
    public ESvoRayServerIcon Icon
    {
        get => (ESvoRayServerIcon)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }
}
