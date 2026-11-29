using System.Windows.Automation;
using System.Windows.Interop;

namespace v2rayN.Views;

/// <summary>
/// SvoRay's own title bar (TitleBar in MainWindow.xaml): the window buttons, the maximised
/// window's inset, and the maximise button's answer to the system's hit test, which is what
/// makes Windows 11 show its snap layouts over it.
/// </summary>
public partial class MainWindow
{
    private const int WmNcHitTest = 0x0084;
    private const int WmNcMouseMove = 0x00A0;
    private const int WmNcLButtonDown = 0x00A1;
    private const int WmNcLButtonUp = 0x00A2;
    private const int WmNcMouseLeave = 0x02A2;
    private const int HtMaxButton = 9;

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

    /// <summary>
    /// A maximised window reaches past the screen by its resize border; the content steps back in
    /// by as much. The maximise button turns into restore.
    /// </summary>
    private void UpdateTitleBarState()
    {
        var maximized = WindowState == WindowState.Maximized;
        var frame = SystemParameters.WindowNonClientFrameThickness.Left + SystemParameters.WindowResizeBorderThickness.Left;
        WindowRoot.Margin = maximized ? new Thickness(frame) : new Thickness(0);
        btnWindowMaximize.Content = maximized ? "\uE923" : "\uE922";
        var text = maximized ? ResUI.SvoRayWindowRestore : ResUI.SvoRayWindowMaximize;
        AutomationProperties.SetName(btnWindowMaximize, text);
    }

    /// <summary>
    /// Over the maximise button the window answers the system's hit test with "maximise button":
    /// Windows 11 then opens its snap layouts on hover. The system now owns the pointer there,
    /// so the button's hover and press look and its click come from the non-client messages.
    /// </summary>
    private IntPtr TitleBarHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WmNcHitTest:
                if (IsOverMaximize(lParam))
                {
                    handled = true;
                    return new IntPtr(HtMaxButton);
                }
                break;

            case WmNcMouseMove:
                btnWindowMaximize.Tag = wParam.ToInt32() == HtMaxButton ? "hover" : null;
                break;

            case WmNcMouseLeave:
                btnWindowMaximize.Tag = null;
                break;

            case WmNcLButtonDown when wParam.ToInt32() == HtMaxButton:
                btnWindowMaximize.Tag = "pressed";
                handled = true;
                break;

            case WmNcLButtonUp when wParam.ToInt32() == HtMaxButton:
                btnWindowMaximize.Tag = null;
                handled = true;
                ToggleMaximized();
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
        var value = lParam.ToInt64();
        var screen = new Point((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF));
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
}
