using System.Windows.Automation;
using System.Windows.Interop;

namespace v2rayN.Views;

/// <summary>
/// SvoRay's own title bar (TitleBar in MainWindow.xaml): the window buttons, the maximised
/// window's bounds, and the maximise button's answer to the system's hit test, which is what
/// makes Windows 11 show its snap layouts over it.
/// </summary>
public partial class MainWindow
{
    private const int WmGetMinMaxInfo = 0x0024;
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
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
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

    /// <summary>The maximise button turns into restore and back.</summary>
    private void UpdateTitleBarState()
    {
        var maximized = WindowState == WindowState.Maximized;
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
            case WmGetMinMaxInfo:
                FitMaximizedToWorkArea(hwnd, lParam);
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

    /// <summary>
    /// A maximised window takes exactly its monitor's work area. Without a system frame it would
    /// otherwise reach past the screen by the frame's width - showing on the next monitor and
    /// covering an auto-hidden taskbar, which then never comes up. With an auto-hidden taskbar
    /// it leaves the bottom pixel row free, as the shell needs it to bring the taskbar up.
    /// </summary>
    private static void FitMaximizedToWorkArea(IntPtr hwnd, IntPtr lParam)
    {
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            return;
        }

        var limits = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        var work = info.Work;
        limits.MaxPosition.X = work.Left - info.Monitor.Left;
        limits.MaxPosition.Y = work.Top - info.Monitor.Top;
        limits.MaxSize.X = work.Right - work.Left;
        limits.MaxSize.Y = work.Bottom - work.Top;

        var appBar = new AppBarData { Size = Marshal.SizeOf<AppBarData>() };
        if ((SHAppBarMessage(AbmGetState, ref appBar).ToInt64() & AbsAutoHide) != 0
            && work.Bottom == info.Monitor.Bottom)
        {
            limits.MaxSize.Y -= 1;
        }
        Marshal.StructureToPtr(limits, lParam, false);
    }
}
