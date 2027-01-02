using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace ServiceLib.Services;

[SupportedOSPlatform("windows")]
internal sealed class SvoRayWindowsWintunHost : ISvoRayWintunHost
{
    private const uint CmLocateDevNodeNormal = 0;
    private const uint CrSuccess = 0;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint devInst, string pDeviceID, uint ulFlags);

    public bool IsDevicePresent(string deviceId)
        => CM_Locate_DevNodeW(out _, deviceId, CmLocateDevNodeNormal) == CrSuccess;

    public bool DeviceExists(string id)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id);
        return key != null;
    }

    public async Task<int?> RemoveDevice(string id)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList = { "/remove-device", id }
        };
        using var process = Process.Start(info) ?? throw new InvalidOperationException();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            return process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
            return null;
        }
    }

    public Task Delay(int milliseconds) => Task.Delay(milliseconds);
    public void Log(string message) => Logging.SaveLog(message);
    public void Warn(string message) => NLog.LogManager.GetLogger("Log1").Warn(message);

    public bool HasOtherActiveAdapters() => NetworkInterface.GetAllNetworkInterfaces().Any(adapter =>
        SvoRayWintun.IsOtherActive(adapter.Name, adapter.Description, adapter.OperationalStatus));

    private const int ScManagerConnect = 1;
    private const int ServiceQueryStatus = 4;
    private const int Delete = 0x10000;
    private const int MarkedForDelete = 1072;
    private const int ServiceStopped = 1;
    private const int ScStatusProcessInfo = 0;

    public WintunServiceStatus QueryService()
    {
        var error = AccessService(false, out var status);
        if (error != 0)
        {
            Log($"Wintun: service query failed ({error})");
        }
        return status;
    }

    public int DeleteStoppedService() => AccessService(true, out _);

    private static int AccessService(bool delete, out WintunServiceStatus status)
    {
        status = default;
        using var manager = OpenSCManager(null, null, ScManagerConnect);
        if (manager.IsInvalid)
        {
            return Marshal.GetLastWin32Error();
        }
        using var service = OpenService(manager, "wintun", ServiceQueryStatus | (delete ? Delete : 0));
        if (service.IsInvalid || !QueryServiceStatusEx(service, ScStatusProcessInfo, out var info,
                Marshal.SizeOf<ServiceStatusProcess>(), out _))
        {
            var error = Marshal.GetLastWin32Error();
            status = new(false, false, 0, error == MarkedForDelete);
            return error;
        }

        status = new(true, info.CurrentState == ServiceStopped, info.Win32ExitCode, info.Win32ExitCode == MarkedForDelete);
        if (!delete)
        {
            return 0;
        }
        // Check again on the actual handle used for deletion.
        if (SvoRayWintunResetGate.Evaluate(status, false, 0) != WintunRecovery.ShowReset)
        {
            return -1; // State changed before deletion.
        }
        if (DeleteService(service))
        {
            return 0;
        }
        var result = Marshal.GetLastWin32Error();
        status = status with { IsMarkedForDeletion = result == MarkedForDelete };
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatusProcess
    {
        public uint ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode;
        public uint CheckPoint, WaitHint, ProcessId, ServiceFlags;
    }

    private sealed class ServiceHandle() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => CloseServiceHandle(handle);
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ServiceHandle OpenSCManager(string? machine, string? database, int access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ServiceHandle OpenService(ServiceHandle manager, string name, int access);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatusEx(ServiceHandle service, int level, out ServiceStatusProcess status,
        int size, out int needed);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DeleteService(ServiceHandle service);

    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(IntPtr handle);
}
