namespace ServiceLib.Manager;

public partial class CoreManager
{
    private static readonly SvoRayTunMarker TunMarker = new(() => Utils.GetConfigPath("wintun.running"));
    private bool _tunDeviceMayBeStale = Utils.IsWindows() && TunMarker.Exists;
    private bool _tunInPreCore;
    private bool _tunInMainCore;
    private SvoRayCoreExit _earlyTunExit;

    private ProcessService? TunProcess => _tunInPreCore ? _processPreService : _tunInMainCore ? _processService : null;

    internal SvoRayCoreExit TunExit => TunProcess is { HasExited: true } process
        ? SvoRayCoreExitClassifier.ClassifyExit(process.RecentOutput)
        : _earlyTunExit;

    private void BeginTun(bool preCore)
    {
        _tunInPreCore = preCore;
        _tunInMainCore = !preCore;
        _earlyTunExit = SvoRayCoreExit.Unknown;
        TunMarker.Set(true);
    }

    private async Task StopCoreProcessAsync(ProcessService process)
    {
        var tun = process == TunProcess;
        var cleanStop = tun && !process.HasExited;
        await process.StopAsync();
        if (tun)
        {
            _tunDeviceMayBeStale = !cleanStop || !process.HasExited;
            if (!_tunDeviceMayBeStale)
            {
                TunMarker.Set(false);
            }
        }
        process.Dispose();
    }

    private void ClearTunState()
    {
        _tunInPreCore = _tunInMainCore = false;
        _earlyTunExit = SvoRayCoreExit.Unknown;
    }

    private async Task<bool> PrepareTunAsync(bool isTun, bool stoppedTun)
    {
        if (!Utils.IsWindows() || !isTun)
        {
            return false;
        }
        if (CoreSwitchPlanner.ShouldRemoveTunDevices(true, isTun, _tunDeviceMayBeStale))
        {
            await WindowsUtils.RemoveTunDevice();
            SwitchTiming.Mark("checked stale tun devices");
            return true;
        }
        if (stoppedTun)
        {
            await SvoRayWintun.Windows.WaitForRelease();
        }
        return false;
    }

    private async Task RecordTunStartAsync()
    {
        if (IsCoreRunning)
        {
            _tunDeviceMayBeStale = false;
        }
        else
        {
            await ReadTunExitAsync();
        }
    }

    private async Task CaptureTunExitAsync(ProcessService process)
    {
        await process.DrainOutputAsync();
        _earlyTunExit = SvoRayCoreExitClassifier.ClassifyExit(process.RecentOutput);
        // Keep the pre-core requirement even on an early exit. The main process alone
        // cannot carry TUN traffic and must not make the connection look healthy.
        _tunDeviceMayBeStale = true;
    }

    internal async Task<SvoRayCoreExit> ReadTunExitAsync()
    {
        if (TunProcess is { HasExited: true } process)
        {
            await process.DrainOutputAsync();
        }
        return TunExit;
    }
}
