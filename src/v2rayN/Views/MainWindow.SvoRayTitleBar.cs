using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace v2rayN.Views;

/// <summary>
/// SvoRay's own title bar (TitleBar in MainWindow.xaml): the window buttons, the maximised
/// window's bounds, and the maximise button's answer to the system's hit test, which is what
/// makes Windows 11 show its snap layouts over it.
/// </summary>
public partial class MainWindow
{
    private const int WmNcCalcSize = 0x0083;
    private const int WmNcHitTest = 0x0084;
    private const int WmNcMouseMove = 0x00A0;
    private const int WmNcLButtonDown = 0x00A1;
    private const int WmNcLButtonUp = 0x00A2;
    private const int WmNcLButtonDblClk = 0x00A3;
    private const int WmNcMouseLeave = 0x02A2;
    private const int HtMaxButton = 9;
    private const int MonitorDefaultToNearest = 2;
    private const int AbmGetState = 4;
    private const int AbsAutoHide = 1;

    /// <summary>The maximise button was pressed through the system's hit test and not yet released.</summary>
    private bool _maximizePressed;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public int Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public int CallbackMessage;
        public int Edge;
        public NativeRect Rect;
        public IntPtr Param;
    }

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(int message, ref AppBarData data);

    private void InitTitleBar()
    {
        btnWindowMinimize.Click += (_, _) => WindowState = WindowState.Minimized;
        btnWindowMaximize.Click += (_, _) => ToggleMaximized();
        btnWindowClose.Click += (_, _) => Close();
        StateChanged += (_, _) => UpdateTitleBarState();
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(TitleBarHook);
        UpdateTitleBarState();
    }

    private void ToggleMaximized()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    /// <summary>The caption height of the normal window: the bar's 34 less the resize border the system counts into it.</summary>
    private const double CaptionHeight = 28;

    /// <summary>
    /// The maximise button turns into restore and back. Maximised, the window's top edge lies
    /// above the screen by its frame, and the system measures the caption from that edge: the
    /// caption grows by as much, so the whole visible bar still drags and double-clicks.
    /// </summary>
    private void UpdateTitleBarState()
    {
        var maximized = WindowState == WindowState.Maximized;
        if (WindowChrome.GetWindowChrome(this) is { } chrome)
        {
            chrome.CaptionHeight = CaptionHeight + (maximized ? MaximizedOverhang() : 0);
        }
        btnWindowMaximize.Content = maximized ? "" : "";
        AutomationProperties.SetName(btnWindowMaximize, maximized ? ResUI.SvoRayWindowRestore : ResUI.SvoRayWindowMaximize);
    }

    /// <summary>
    /// Over the maximise button the window answers the system's hit test with "maximise button":
    /// Windows 11 then opens its snap layouts on hover. The system now owns the pointer there,
    /// so the button's hover and press look and its click come from the non-client messages.
    /// The hook runs before WindowChrome's (HwndSource calls hooks newest first).
    /// </summary>
    private IntPtr TitleBarHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        var overMaximize = wParam.ToInt64() == HtMaxButton;
        switch (msg)
        {
            // Maximised, the client area is the monitor's work area. WindowChrome makes the whole
            // window client area, and a maximised window reaches past the screen by its frame.
            case WmNcCalcSize when wParam != IntPtr.Zero && IsZoomed(hwnd):
                if (FitClientToWorkArea(hwnd, lParam))
                {
                    handled = true;
                }
                break;

            case WmNcHitTest:
                if (IsOverMaximize(lParam))
                {
                    handled = true;
                    return new IntPtr(HtMaxButton);
                }
                break;

            case WmNcMouseMove:
                if (!overMaximize)
                {
                    _maximizePressed = false;
                }
                btnWindowMaximize.Tag = overMaximize ? (_maximizePressed ? "pressed" : "hover") : null;
                break;

            case WmNcMouseLeave:
                _maximizePressed = false;
                btnWindowMaximize.Tag = null;
                break;

            // The second press of a double click arrives as a double click: a press all the same.
            case WmNcLButtonDown or WmNcLButtonDblClk when overMaximize:
                _maximizePressed = true;
                btnWindowMaximize.Tag = "pressed";
                handled = true;
                break;

            // Only a release that ends a press on the button clicks it, not a drag that ends there.
            case WmNcLButtonUp when overMaximize:
                handled = true;
                btnWindowMaximize.Tag = "hover";
                if (_maximizePressed)
                {
                    _maximizePressed = false;
                    ToggleMaximized();
                }
                break;
        }
        return IntPtr.Zero;
    }

    private bool IsOverMaximize(IntPtr lParam)
    {
        if (!btnWindowMaximize.IsVisible)
        {
            return false;
        }
        // Signed 16-bit screen coordinates: a monitor left of or above the main one gives
        // negative ones. Unchecked, as the project checks arithmetic for overflow.
        var value = lParam.ToInt64();
        var screen = new Point(unchecked((short)value), unchecked((short)(value >> 16)));
        try
        {
            var point = btnWindowMaximize.PointFromScreen(screen);
            return point.X >= 0 && point.Y >= 0 && point.X < btnWindowMaximize.ActualWidth && point.Y < btnWindowMaximize.ActualHeight;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>How far, in device-independent units, the maximised window's top edge lies above its work area.</summary>
    private double MaximizedOverhang()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (hwnd == IntPtr.Zero || monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info) || !GetWindowRect(hwnd, out var rect))
        {
            return 0;
        }
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        return Math.Max(0, info.Work.Top - rect.Top) / (scale > 0 ? scale : 1);
    }

    /// <summary>
    /// Sets a maximised window's client area to its monitor's work area: nothing of the page is
    /// off screen, nothing shows on the next monitor, and an auto-hidden taskbar keeps the bottom
    /// pixel row it needs to come up. The window rectangle still reaches past the screen, as
    /// Windows maximises it; only the client area inside it is fitted.
    /// </summary>
    private static bool FitClientToWorkArea(IntPtr hwnd, IntPtr lParam)
    {
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            return false;
        }

        // The first rectangle of NCCALCSIZE_PARAMS: the window's new rectangle on the way in,
        // its client area on the way out.
        var client = info.Work;
        var appBar = new AppBarData { Size = Marshal.SizeOf<AppBarData>() };
        if ((SHAppBarMessage(AbmGetState, ref appBar).ToInt64() & AbsAutoHide) != 0 && client.Bottom == info.Monitor.Bottom)
        {
            client.Bottom -= 1;
        }
        Marshal.StructureToPtr(client, lParam, false);
        return true;
    }
}
