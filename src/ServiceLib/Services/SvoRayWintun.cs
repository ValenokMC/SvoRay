namespace ServiceLib.Services;

internal interface ISvoRayWintunHost
{
    bool DeviceExists(string id);
    bool IsDevicePresent(string deviceId);
    Task<int?> RemoveDevice(string id);
    Task Delay(int milliseconds);
    WintunServiceStatus QueryService();
    bool HasOtherActiveAdapters();
    int DeleteStoppedService();
    void Log(string message);
    void Warn(string message);
}

internal sealed class SvoRayWintun(ISvoRayWintunHost host)
{
    private static readonly string[] Names = ["wintunsingbox_tun", "xray_tun"];

    // Wintun derives the instance ID from the adapter name.
    private static readonly string[] DeviceIds = Names.Select(name =>
        @"SWD\Wintun\" + new Guid(MD5.HashData(Encoding.UTF8.GetBytes(name))).ToString("B")).ToArray();

    [SupportedOSPlatform("windows")]
    public static SvoRayWintun Windows { get; } = new(new SvoRayWindowsWintunHost());

    internal static bool IsOtherActive(string name, string description, OperationalStatus status)
        => status == OperationalStatus.Up && description.Contains("Wintun", StringComparison.OrdinalIgnoreCase)
            && !Names.Contains(name, StringComparer.OrdinalIgnoreCase);

    public async Task RemoveStaleDevices()
    {
        foreach (var id in DeviceIds)
        {
            try
            {
                if (!host.DeviceExists(id))
                {
                    continue;
                }

                var result = await host.RemoveDevice(id);
                host.Log($"Wintun: pnputil {id} exit code {result?.ToString() ?? "timeout"}");
                if (await WaitUntilGone(() => host.DeviceExists(id), 250, 5000))
                {
                    await host.Delay(1000);
                }
                else
                {
                    host.Warn($"Wintun device {id} still present after 5 seconds");
                }
            }
            catch (Exception ex)
            {
                host.Warn($"Wintun cleanup failed ({ex.GetType().Name})");
            }
        }
    }

    public async Task WaitForRelease()
    {
        try
        {
            // Windows can keep the registry key after the device has left the live tree.
            await WaitUntilGone(() => DeviceIds.Any(host.IsDevicePresent), 150, 1500);
        }
        catch (Exception ex)
        {
            host.Warn($"Wintun release check failed ({ex.GetType().Name})");
        }
    }

    private async Task<bool> WaitUntilGone(Func<bool> exists, int interval, int limit)
    {
        for (var elapsed = 0; exists(); elapsed += interval)
        {
            if (elapsed >= limit)
            {
                return false;
            }
            await host.Delay(interval);
        }
        return true;
    }

    public WintunRecovery Diagnose(int attempts)
    {
        if (attempts != 0)
        {
            return WintunRecovery.NeedReboot;
        }
        try
        {
            return SvoRayWintunResetGate.Evaluate(host.QueryService(), host.HasOtherActiveAdapters(), attempts);
        }
        catch (Exception ex)
        {
            host.Warn($"Wintun diagnostics failed ({ex.GetType().Name})");
            return WintunRecovery.NeedReboot;
        }
    }

    public async Task<bool> ResetWintunService(int attempts)
    {
        // The banner can stay open while another VPN starts.
        if (Diagnose(attempts) != WintunRecovery.ShowReset)
        {
            return false;
        }
        try
        {
            var error = host.DeleteStoppedService();
            host.Log($"Wintun: DeleteService result {error}");
            if (error != 0)
            {
                return false;
            }
            await RemoveStaleDevices();
            return true;
        }
        catch (Exception ex)
        {
            host.Warn($"Wintun reset failed ({ex.GetType().Name})");
            return false;
        }
    }
}

internal sealed class SvoRayTunMarker(Func<string> path)
{
    public bool Exists => TryAccess(() => File.Exists(path()));

    public void Set(bool running) => TryAccess(() =>
    {
        if (running)
        {
            // Never truncate an existing file or follow a link to write through it.
            if (!File.Exists(path()))
            {
                using var marker = File.Open(path(), FileMode.CreateNew, FileAccess.Write);
            }
        }
        else
        {
            File.Delete(path());
        }
        return true;
    });

    private static bool TryAccess(Func<bool> access)
    {
        try
        {
            return access();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("Wintun marker", ex);
            return false;
        }
    }
}
