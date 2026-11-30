using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace v2rayN.Common;

/// <summary>
/// Brings a SvoRay window in front of the program the user is in (the browser, after a captcha).
/// Windows lets a program that did not get the last input take the foreground only in some
/// cases, so a plain Activate can be refused. Then SvoRay briefly joins the input of the window in
/// front (AttachThreadInput), which lets it take the foreground, and lets go at once. No key
/// presses are faked: a synthetic Alt would reach the browser and open its menu. Should Windows
/// still refuse, the taskbar button flashes until the window is opened.
/// </summary>
public static class SvoRayForeground
{
    /// <summary>True when the window ended up in front; false when only its taskbar button flashes.</summary>
    public static bool BringToFront(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0)
        {
            return false;
        }
        if (GetForegroundWindow() == hwnd || SetForegroundWindow(hwnd) && GetForegroundWindow() == hwnd)
        {
            return true;
        }

        var foreground = GetForegroundWindow();
        var foregroundThread = foreground == 0 ? 0 : GetWindowThreadProcessId(foreground, out _);
        var ownThread = GetCurrentThreadId();
        if (foregroundThread != 0 && foregroundThread != ownThread && AttachThreadInput(ownThread, foregroundThread, true))
        {
            try
            {
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            finally
            {
                AttachThreadInput(ownThread, foregroundThread, false);
            }
        }
        if (GetForegroundWindow() == hwnd)
        {
            return true;
        }

        var flash = new FlashWindowInfo
        {
            Size = (uint)Marshal.SizeOf<FlashWindowInfo>(),
            Window = hwnd,
            Flags = FlashAll | FlashUntilForeground,
        };
        FlashWindowEx(ref flash);
        return false;
    }

    private const uint FlashAll = 0x3;
    private const uint FlashUntilForeground = 0xC;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashWindowInfo
    {
        public uint Size;
        public nint Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint attach, uint attachTo, [MarshalAs(UnmanagedType.Bool)] bool doAttach);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashWindowInfo info);
}
