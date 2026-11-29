using MaterialDesignThemes.Wpf;

namespace v2rayN.Common;

/// <summary>
/// The icon a server list draws for a server whose name has no flag (<see cref="SvoRayServerIcon"/>):
/// a shield for WireGuard and WARP, a phone for FreeTurn, which rides on VK calls, and a plain
/// server for the rest. For <see cref="ESvoRayServerIcon.None"/> the list shows the flag and
/// collapses the icon, so the kind returned then does not matter.
/// </summary>
public sealed class SvoRayServerIconConverter : IValueConverter
{
    public static PackIconKind KindOf(ESvoRayServerIcon icon) => icon switch
    {
        ESvoRayServerIcon.WireGuard => PackIconKind.ShieldLockOutline,
        ESvoRayServerIcon.FreeTurn => PackIconKind.PhoneOutline,
        _ => PackIconKind.Server,
    };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => KindOf(value is ESvoRayServerIcon icon ? icon : ESvoRayServerIcon.Server);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
