namespace ServiceLib.ViewModels;

public partial class MainWindowViewModel
{
    private int _wintunResetAttempts;

    [Reactive]
    public partial WintunRecovery? DriverRecovery { get; private set; }

    private bool ReportWintunFailure()
    {
        if (!Utils.IsWindows() || !_config.TunModeItem.EnableTun || !IsSvoRayConnectionRequested(_config)
            || CoreManager.Instance.TunExit != SvoRayCoreExit.WintunStuck)
        {
            return false;
        }

        var recovery = DriverRecovery ?? SvoRayWintun.Windows.Diagnose(_wintunResetAttempts);
        var text = recovery == WintunRecovery.ShowReset ? ResUI.SvoRayWintunStuck : ResUI.SvoRayWintunReboot;
        StatusBarViewModel.SetConnectionState(ESvoRayConnectionState.Error, text);
        if (DriverRecovery == recovery)
        {
            return true;
        }

        DriverRecovery = recovery;
        Logging.SaveLog($"Wintun: adapter setup failed ({recovery})");
        AppEvents.TrayNoticeRequested.Publish((ResUI.SvoRayCoreRestartGaveUpTitle, text));
        return true;
    }

    public Task ResetWintunAsync() => Reload(keepIfUnchanged: false, resetWintun: true);

    // Called inside the reload semaphore so a second click cannot race the fresh checks or launch.
    private async Task<bool> TryResetWintunAsync()
    {
        if (!Utils.IsWindows() || DriverRecovery != WintunRecovery.ShowReset || _wintunResetAttempts != 0
            || !_config.TunModeItem.EnableTun || !IsSvoRayConnectionRequested(_config)
            || CoreManager.Instance.IsCoreRunning || CoreManager.Instance.TunExit != SvoRayCoreExit.WintunStuck)
        {
            return false;
        }

        DriverRecovery = null;
        StatusBarViewModel.SetConnectionState(ESvoRayConnectionState.Connecting);
        _coreUpSince = null;
        var attempts = _wintunResetAttempts++;
        var tun = SvoRayWintun.Windows;
        if (await Task.Run(() => tun.ResetWintunService(attempts)))
        {
            return true;
        }

        // The attempt is spent. Restore the final error even if the restart loop owns the UI.
        ReportWintunFailure();
        return false;
    }
}
