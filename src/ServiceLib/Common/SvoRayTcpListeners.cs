namespace ServiceLib.Common;

/// <summary>A listening TCP socket and the process that holds it.</summary>
public readonly record struct SvoRayTcpListener(IPAddress Address, int Port, int ProcessId);

/// <summary>
/// Which process listens on a local TCP port. SvoRay opens a local page only when the program it
/// started is the one answering there: the FreeTurn client serves its captcha page on a fixed
/// port, and any other program of the user could have taken that port first.
/// </summary>
public static class SvoRayTcpListeners
{
    /// <summary>The listening TCP sockets of this computer, IPv4 and IPv6; empty where they cannot be read.</summary>
    public static IReadOnlyList<SvoRayTcpListener> Current()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }
        var listeners = new List<SvoRayTcpListener>();
        try
        {
            ReadTable(AfInet, listeners);
            ReadTable(AfInet6, listeners);
        }
        catch (Exception ex)
        {
            // Nothing read means no program is confirmed: a page is then not opened, never opened blindly.
            Logging.SaveLog($"SvoRayTcpListeners: {ex.GetType().Name}");
            return [];
        }
        return listeners;
    }

    /// <summary>
    /// Whether <paramref name="processId"/> alone answers on <paramref name="port"/> of loopback: it
    /// listens on 127.0.0.1 or ::1 there, and no other process listens on that port on a loopback
    /// or wildcard address (a browser asking for <c>localhost</c> may reach either IP version).
    /// </summary>
    public static bool IsOwnedBy(IEnumerable<SvoRayTcpListener> listeners, int port, int processId)
    {
        var reachable = listeners
            .Where(l => l.Port == port
                && (IPAddress.IsLoopback(l.Address) || l.Address.Equals(IPAddress.Any) || l.Address.Equals(IPAddress.IPv6Any)))
            .ToList();
        return reachable.Any(l => l.ProcessId == processId && IPAddress.IsLoopback(l.Address))
            && reachable.All(l => l.ProcessId == processId);
    }

    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const int TcpTableOwnerPidListener = 3;
    private const uint ErrorInsufficientBuffer = 122;

    // MIB_TCPROW_OWNER_PID: state, local address, local port, remote address, remote port, pid.
    private const int RowV4Size = 24;

    // MIB_TCP6ROW_OWNER_PID: local address (16), scope id, local port, remote address (16),
    // remote scope id, remote port, state, pid.
    private const int RowV6Size = 56;

    private static void ReadTable(int family, List<SvoRayTcpListener> listeners)
    {
        var size = 0;
        var table = IntPtr.Zero;
        try
        {
            var read = false;
            for (var attempt = 0; attempt < 4 && !read; attempt++)
            {
                var rc = GetExtendedTcpTable(table, ref size, false, family, TcpTableOwnerPidListener, 0);
                if (rc == 0 && table != IntPtr.Zero)
                {
                    read = true;
                    break;
                }
                if (rc != ErrorInsufficientBuffer)
                {
                    return;
                }
                if (table != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(table);
                    table = IntPtr.Zero;
                }
                // A little more than asked for: the table can grow between the two calls.
                size += 1024;
                table = Marshal.AllocHGlobal(size);
            }
            if (!read)
            {
                return;
            }

            var count = Marshal.ReadInt32(table);
            var rowSize = family == AfInet ? RowV4Size : RowV6Size;
            if (count < 0 || 4 + ((long)count * rowSize) > size)
            {
                return;
            }
            for (var i = 0; i < count; i++)
            {
                var row = table + 4 + (i * rowSize);
                listeners.Add(family == AfInet ? ReadV4(row) : ReadV6(row));
            }
        }
        finally
        {
            if (table != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(table);
            }
        }
    }

    private static SvoRayTcpListener ReadV4(IntPtr row)
    {
        var address = new IPAddress(unchecked((uint)Marshal.ReadInt32(row, 4)));
        return new(address, NetworkPort(Marshal.ReadInt32(row, 8)), Marshal.ReadInt32(row, 20));
    }

    private static SvoRayTcpListener ReadV6(IntPtr row)
    {
        var bytes = new byte[16];
        Marshal.Copy(row, bytes, 0, 16);
        var address = new IPAddress(bytes, unchecked((uint)Marshal.ReadInt32(row, 16)));
        return new(address, NetworkPort(Marshal.ReadInt32(row, 20)), Marshal.ReadInt32(row, 52));
    }

    /// <summary>A port as the table keeps it: in network byte order, in the low 16 bits.</summary>
    private static int NetworkPort(int value) => ((value & 0xFF) << 8) | ((value >> 8) & 0xFF);

    [DllImport("iphlpapi.dll", SetLastError = false)]
    private static extern uint GetExtendedTcpTable(IntPtr tcpTable, ref int size, bool order, int ipVersion, int tableClass, uint reserved);
}
