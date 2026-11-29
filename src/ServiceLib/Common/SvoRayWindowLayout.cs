namespace ServiceLib.Common;

/// <summary>Where the main window goes and which minimum it takes.</summary>
public readonly record struct SvoRayWindowBounds(
    double Left, double Top, double Width, double Height,
    double MinWidth, double MinHeight);

/// <summary>
/// The main window's one shape. It used to have two (a phone-shaped simple screen and a desktop
/// advanced one) and changed shape on every switch; now every section lives in the same window,
/// which never resizes itself. Kept free of WPF so the arithmetic is tested.
/// </summary>
public static class SvoRayWindowLayout
{
    public const double DefaultWidth = 560;
    public const double DefaultHeight = 780;
    public const double MinWidth = 460;
    public const double MinHeight = 600;

    /// <summary>
    /// The classic v2rayN section is a wide table with a log under it: it gets a size of its own,
    /// remembered apart from SvoRay's, so widening the window for it never leaves SvoRay's
    /// sections stretched (MainWindow.SvoRayShell.cs, ResizeForSection).
    /// </summary>
    public const double ClassicDefaultWidth = 1100;
    public const double ClassicDefaultHeight = 720;

    /// <summary>Where SvoRay's own sections remember the window size.</summary>
    /// <remarks>
    /// Not "MainWindow", the key v2rayN and SvoRay up to 0.7.1 kept one size under: that size may
    /// be the classic section's, and SvoRay would open stretched with it.
    /// </remarks>
    public const string SizeKey = "MainWindow.SvoRay";

    /// <summary>Where the classic v2rayN section remembers the window size.</summary>
    public const string ClassicSizeKey = "MainWindow.Classic";

    /// <summary>
    /// From this window width on, the navigation can be pinned beside the page. A narrower window
    /// has no room for both, and a pinned navigation falls back to sliding out over the page.
    /// </summary>
    public const double DockedNavigationMinWidth = 820;

    /// <summary>
    /// The bounds the window opens with: the size the user last left it at (or the default),
    /// kept within the minimum and the work area, and centred on the work area. On a work area
    /// smaller than the minimum (a tiny screen, a huge scale) the minimum shrinks to fit it.
    /// </summary>
    public static SvoRayWindowBounds For(double? savedWidth, double? savedHeight,
        double workLeft, double workTop, double workWidth, double workHeight)
        => For(savedWidth, savedHeight, workLeft, workTop, workWidth, workHeight, DefaultWidth, DefaultHeight);

    /// <summary>
    /// As the overload above, with the default size given: the classic section has a wider one.
    /// </summary>
    public static SvoRayWindowBounds For(double? savedWidth, double? savedHeight,
        double workLeft, double workTop, double workWidth, double workHeight,
        double defaultWidth, double defaultHeight)
    {
        var minWidth = Math.Min(MinWidth, workWidth);
        var minHeight = Math.Min(MinHeight, workHeight);
        if (!IsUsableSavedSize(savedWidth, savedHeight, minWidth, minHeight))
        {
            savedWidth = null;
            savedHeight = null;
        }

        var width = Math.Min(Math.Max(savedWidth ?? defaultWidth, minWidth), workWidth);
        var height = Math.Min(Math.Max(savedHeight ?? defaultHeight, minHeight), workHeight);

        var left = workLeft + ((workWidth - width) / 2);
        var top = workTop + ((workHeight - height) / 2);
        return new SvoRayWindowBounds(left, top, width, height, minWidth, minHeight);
    }

    /// <summary>
    /// Whether a remembered size can be used. A size below the minimum never came from the user,
    /// whom the minimum stops: it is what a minimised window measures (about 160x28), written on
    /// exit. Pushed up to the minimum it gave a cramped window that scrolls, so it is dropped for
    /// the default instead. No size at all is usable: it means the default.
    /// </summary>
    /// <remarks>
    /// The minimum is the one the window really had: on a work area lower than
    /// <see cref="MinHeight"/> (a 1366x768 laptop at 125 %, about 576 high) the window can be no
    /// taller than the work area, and the size the user left it at must still count.
    /// </remarks>
    /// <summary>
    /// Where the window's top-left corner goes when it changes size in place (entering or leaving
    /// the classic section): it keeps its corner unless the new size would hang over the work
    /// area, then it moves back in just enough.
    /// </summary>
    public static (double Left, double Top) KeepOnScreen(double left, double top, double width, double height,
        double workLeft, double workTop, double workWidth, double workHeight)
    {
        left = Math.Max(workLeft, Math.Min(left, workLeft + workWidth - width));
        top = Math.Max(workTop, Math.Min(top, workTop + workHeight - height));
        return (left, top);
    }

    public static bool IsUsableSavedSize(double? savedWidth, double? savedHeight,
        double minWidth = MinWidth, double minHeight = MinHeight)
    {
        if (savedWidth is null && savedHeight is null)
        {
            return true;
        }
        if (savedWidth is not { } width || savedHeight is not { } height
            || !double.IsFinite(width) || !double.IsFinite(height))
        {
            return false;
        }
        return width >= minWidth && height >= minHeight;
    }

    /// <summary>
    /// Whether the navigation stands beside the page: only when the user pinned it and the window
    /// is wide enough. Otherwise it is the icon rail that slides out over the page.
    /// </summary>
    public static bool IsNavigationDocked(bool pinned, double windowWidth)
        => pinned && CanDockNavigation(windowWidth);

    /// <summary>Whether the window is wide enough to offer the pin at all.</summary>
    public static bool CanDockNavigation(double windowWidth)
        => double.IsFinite(windowWidth) && windowWidth >= DockedNavigationMinWidth;
}
