namespace ServiceLib.Handler;

/// <summary>
/// How long nobody has touched the keyboard or the mouse in this logon session, for the moment
/// of an automatic update (<see cref="SvoRayAutoInstall"/>). A locked screen counts as idle.
/// </summary>
public static class SvoRayUserIdle
{
    /// <summary>The idle time, or zero when Windows does not say (then nobody is taken for away).</summary>
    public static TimeSpan Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            return TimeSpan.Zero;
        }
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info)
            ? SvoRayAutoInstall.IdleFrom(unchecked((uint)Environment.TickCount), info.Time)
            : TimeSpan.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
