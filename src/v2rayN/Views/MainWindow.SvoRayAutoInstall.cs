using System.Windows.Threading;
using ServiceLib.Services;

namespace v2rayN.Views;

/// <summary>
/// "Automatic updates" (<see cref="SvoRayAutoInstall"/>): an update offered and still not
/// installed a week after it was first offered is downloaded, checked against SHA256SUMS.txt like
/// a clicked one, and installed at a safe moment. And the first start after any update
/// (<see cref="SvoRayUpdateRelaunch"/>): back in the tray if that is where SvoRay was, with the
/// VPN as it was.
/// </summary>
public partial class MainWindow
{
    private SvoRayRelaunchPlan _relaunchPlan = new(ESvoRayRelaunchOutcome.None, false, false, null);
    private DispatcherTimer? _autoInstallTimer;
    private bool _autoInstallRunning;
    private DateTimeOffset _autoInstallRetryAfter;

    /// <summary>An installer the automatic install downloaded and verified, held open until it runs.</summary>
    private SvoRayVerifiedInstaller? _readyInstaller;

    private SvoRayRelease? _readyRelease;

    /// <summary>Started in the tray: the setting, the logon task, or an update that found SvoRay there.</summary>
    private bool StartsHidden => _config.UiItem.AutoHideStartup || App.StartedAtLogon || _relaunchPlan.StartHidden;

    #region Start after an update

    /// <summary>
    /// Reads, and clears, what the last session left before it handed over to the installer.
    /// The connection needs nothing from here as a rule: its switches are in the config, which the
    /// update does not touch, so this start brings it back like any start with the VPN on (the kill
    /// switch first, in the constructor, then the core). <see cref="SvoRayRelaunchPlan.Reconnect"/>
    /// covers a start that finds those switches lost.
    /// </summary>
    private void HandleUpdateRelaunch()
    {
        var marker = _config.SvoRayItem.UpdateRelaunch;
        if (marker is null)
        {
            if (App.UpdateInstallerExit is { } exit)
            {
                Logging.SaveLog($"SvoRay update: started by the update watcher (installer exit code {exit})");
            }
            return;
        }

        _relaunchPlan = SvoRayUpdateRelaunch.Plan(marker, CurrentVersion, DateTimeOffset.UtcNow,
            MainWindowViewModel.IsSvoRayConnectionRequested(_config), _config.SvoRayItem.Mode, App.UpdateInstallerExit);
        _config.SvoRayItem.UpdateRelaunch = null;
        _ = ConfigHandler.SaveConfig(_config);

        var target = _relaunchPlan.Target?.ToString(3) ?? "?";
        switch (_relaunchPlan.Outcome)
        {
            case ESvoRayRelaunchOutcome.Updated:
                Logging.SaveLog($"SvoRay update: now running {CurrentVersion.ToString(3)}{(marker.Automatic ? ", installed automatically" : string.Empty)}");
                break;

            case ESvoRayRelaunchOutcome.NotUpdated:
                // The installer rolled back. The next check finds the release again and, for the
                // automatic install, counts this as one of its attempts (SvoRayAutoInstall.RecordAttempt).
                var exit = App.UpdateInstallerExit is { } code ? $"installer exit code {code}" : "installer exit code unknown";
                Logging.SaveLog($"SvoRay update: {target} did not install ({exit}); still running {CurrentVersion.ToString(3)}");
                break;

            default:
                Logging.SaveLog("SvoRay update: an old hand-over note was dropped");
                break;
        }
        if (_relaunchPlan.Reconnect)
        {
            Logging.SaveLog("SvoRay update: the VPN was on before the update but its switches are off now; connecting again");
        }
    }

    /// <summary>Says how the update went, once the window is there.</summary>
    private void ReportUpdateRelaunch()
    {
        if (_relaunchPlan.Outcome == ESvoRayRelaunchOutcome.Updated)
        {
            ShowNotice(string.Format(ResUI.SvoRayUpdatedNotice, CurrentVersion.ToString(3)), ESvoRayNoticeKind.Success);
        }
        else if (_relaunchPlan.Outcome == ESvoRayRelaunchOutcome.NotUpdated)
        {
            ShowStatus(string.Format(ResUI.SvoRayUpdateNotInstalled, _relaunchPlan.Target?.ToString(3) ?? string.Empty), true);
        }
    }

    #endregion Start after an update

    #region Automatic install

    private void StartAutoInstallTimer()
    {
        if (_autoInstallTimer is not null)
        {
            return;
        }
        _autoInstallTimer = new DispatcherTimer { Interval = SvoRayAutoInstall.PollInterval };
        _autoInstallTimer.Tick += async (_, _) => await AdvanceAutoInstallAsync();
        _autoInstallTimer.Start();
    }

    /// <summary>
    /// One step, every minute: nothing while no offered update is a week old; then download and
    /// verify the installer (a failure is logged and tried again after <see cref="SvoRayAppUpdate.CheckInterval"/>);
    /// then wait for the safe moment and install, with a tray notice first.
    /// </summary>
    private async Task AdvanceAutoInstallAsync()
    {
        if (_autoInstallRunning || _appUpdateBusy)
        {
            return;
        }
        _autoInstallRunning = true;
        try
        {
            var item = _config.SvoRayItem;
            var now = DateTimeOffset.UtcNow;
            var known = _readyRelease?.Version ?? _availableRelease?.Version
                ?? SvoRayAppUpdate.ParseVersion(item.AvailableUpdateVersion);
            var due = SvoRayAutoInstall.CheckDue(item, CurrentVersion, known, now);
            if (due != ESvoRayAutoInstallStep.Install)
            {
                if (due is ESvoRayAutoInstallStep.Off or ESvoRayAutoInstallStep.NothingPending)
                {
                    ReleaseReadyInstaller();
                }
                return;
            }

            if (_readyInstaller is null)
            {
                await PrepareAutoInstallAsync(now);
                return;
            }

            var situation = new SvoRayAutoInstallSituation(
                GameRunning: await Task.Run(() => SvoRayRunningGames.IsAnyRunning(item.CustomGameFolders, DateTime.UtcNow)),
                Idle: SvoRayUserIdle.Read(),
                InTray: !IsVisible || WindowState == WindowState.Minimized,
                // Connecting, or the user has the update window open and is deciding.
                Busy: _lastConnectionState == ESvoRayConnectionState.Connecting
                    || OwnedWindows.OfType<SvoRayUpdateWindow>().Any());
            if (SvoRayAutoInstall.Decide(item, CurrentVersion, _readyRelease!.Version, now, situation)
                != ESvoRayAutoInstallStep.Install)
            {
                return;
            }

            await RunAutoInstallAsync(situation);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay automatic update", ex);
        }
        finally
        {
            _autoInstallRunning = false;
        }
    }

    /// <summary>Gets the release's links if this session has none yet, then downloads and verifies the installer.</summary>
    private async Task PrepareAutoInstallAsync(DateTimeOffset now)
    {
        // The same rule as the background check: not on a metered connection.
        if (now < _autoInstallRetryAfter || SvoRayMetered.IsMetered)
        {
            return;
        }
        _autoInstallRetryAfter = now + SvoRayAppUpdate.CheckInterval;

        // A version remembered from an earlier start has no download links: look again.
        if (_availableRelease is null && !await CheckAppUpdateAsync(manual: false))
        {
            return;
        }
        if (_availableRelease is not { } release)
        {
            return;
        }

        _appUpdateBusy = true;
        _appUpdateState.IsBusy = true;
        try
        {
            _readyInstaller = await DownloadInstallerAsync(release);
            _readyRelease = release;
            _autoInstallRetryAfter = default;
            Logging.SaveLog($"SvoRay automatic update: {release.Version.ToString(3)} downloaded and verified, waiting for a safe moment");
        }
        catch (SvoRayUpdateException ex)
        {
            Logging.SaveLog($"SvoRay automatic update: {ex.Failure}; trying again at the next check");
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay automatic update: download failed ({ex.GetType().Name}); trying again at the next check");
        }
        finally
        {
            _appUpdateBusy = false;
            _appUpdateState.IsBusy = false;
            ShowAppUpdateState();
        }
    }

    private async Task RunAutoInstallAsync(SvoRayAutoInstallSituation situation)
    {
        var release = _readyRelease!;
        var version = release.Version.ToString(3);
        SvoRayAutoInstall.RecordAttempt(_config.SvoRayItem, release.Version);
        await ConfigHandler.SaveConfig(_config);
        Logging.SaveLog($"SvoRay automatic update: installing {version} (attempt {SvoRayAutoInstall.Attempts(_config.SvoRayItem, release.Version)}, idle {(int)situation.Idle.TotalMinutes} min, {(situation.InTray ? "in the tray" : "window open")})");

        // Seen before the tray icon goes; clicks wait meanwhile.
        _appUpdateBusy = true;
        ShowTrayNotice(string.Format(ResUI.SvoRayAutoUpdateNotifyTitle, version), ResUI.SvoRayAutoUpdateNotifyText);
        await Task.Delay(TimeSpan.FromSeconds(5));
        _appUpdateBusy = false;

        if (TakeReadyInstaller(release.Version) is { } installer)
        {
            await LaunchInstallerAsync(installer, release.Version, automatic: true);
        }
    }

    /// <summary>The verified installer of <paramref name="version"/>, handed over (the caller disposes it); null when there is none.</summary>
    private SvoRayVerifiedInstaller? TakeReadyInstaller(Version version)
    {
        if (_readyInstaller is null || _readyRelease?.Version != version)
        {
            ReleaseReadyInstaller();
            return null;
        }
        var installer = _readyInstaller;
        _readyInstaller = null;
        _readyRelease = null;
        return installer;
    }

    private void ReleaseReadyInstaller()
    {
        _readyInstaller?.Dispose();
        _readyInstaller = null;
        _readyRelease = null;
    }

    #endregion Automatic install
}
