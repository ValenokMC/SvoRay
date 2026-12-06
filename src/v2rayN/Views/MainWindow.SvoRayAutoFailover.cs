using v2rayN.Manager;

namespace v2rayN.Views;

/// <summary>
/// The core's own failover for a subscription with "Auto (fastest)" on (<see cref="SvoRayAutoFailover"/>):
/// which server the core actually uses (<see cref="SvoRayServerInUse"/> - Xray's access lines,
/// sing-box asked every few seconds), shown on the home screen, and taken over as the automatic
/// choice's own once the core moved to a standby. From then on SvoRay's rounds compare against
/// the server that really carries the traffic, and a sing-box group that would otherwise stay on
/// the standby follows SvoRay's later moves again.
/// </summary>
public partial class MainWindow
{
    /// <summary>How often a sing-box core is asked which server it uses; Xray reports it with every connection.</summary>
    private static readonly TimeSpan FailoverPollInterval = TimeSpan.FromSeconds(10);

    private DispatcherTimer? _failoverTimer;
    private bool _failoverAdopting;

    private IDisposable SubscribeAutoFailover()
    {
        return AppEvents.SvoRayServerInUseChanged
            .AsObservable()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(async _ =>
            {
                UpdateAutoServerLine();
                await AdoptCoreStandbyAsync();
            });
    }

    private void StartFailoverTimer()
    {
        if (_failoverTimer is null)
        {
            _failoverTimer = new DispatcherTimer { Interval = FailoverPollInterval };
            _failoverTimer.Tick += async (_, _) => await TickFailoverAsync();
        }
        _failoverTimer.Start();
    }

    private void StopFailoverTimer() => _failoverTimer?.Stop();

    private async Task TickFailoverAsync()
    {
        try
        {
            var inUse = SvoRayServerInUse.Instance;
            if (inUse.CoreType == ECoreType.sing_box)
            {
                var members = inUse.Members;
                var tag = await Task.Run(() => SvoRayAutoFailover.ResolveSingboxNowAsync(members,
                    ClashApiManager.Instance.GetProxyNowAsync));
                inUse.Observe(tag);
            }
            // A takeover a reload held back is tried again.
            await AdoptCoreStandbyAsync();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay auto failover tick", ex);
        }
    }

    /// <summary>
    /// The core moved to a standby because the chosen server stopped answering: the standby
    /// becomes the automatic choice. The core already sends everything through it, so this
    /// switch changes no traffic: the selector (sing-box) or the proxy outbound (Xray) is pointed
    /// at the server the core already uses.
    /// </summary>
    private async Task AdoptCoreStandbyAsync()
    {
        if (_failoverAdopting || _autoRoundRunning || SvoRayServerInUse.Instance.StandbyInUseId is not { } standbyId)
        {
            return;
        }
        _failoverAdopting = true;
        try
        {
            if (await GetAutoServerContextAsync() is not { } context
                || context.Server.IndexId == standbyId
                || context.SameCore.FirstOrDefault(p => p.IndexId == standbyId) is not { } standby)
            {
                return;
            }
            if (AutoSwitchBlocker() is { } blocker)
            {
                LogAuto($"core failover to {DisplayNameOf(standby)} not taken over yet: {blocker}");
                return;
            }
            var from = DisplayNameOf(context.Server);
            var to = DisplayNameOf(standby);
            LogAuto($"core failover: {from} stopped answering in the core's own checks, it moved to {to}; taken over");
            await ViewModel!.ProfilesViewModel.SetDefaultServer(standbyId, automatic: true);
            _autoLastMoveUtc = DateTime.UtcNow;
            _autoProbeFailures = 0;
            _liveness.Reset();
            _coreTrouble.Reset();
            bnrLiveness.Hide();
            if (_config.SvoRayItem.KillSwitch)
            {
                _ = SvoRayService.ResolveServerAddressesAsync(_config);
            }
            ShowStatus(string.Format(ResUI.SvoRayAutoFailoverMoved, from, to), false);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay auto failover takeover", ex);
        }
        finally
        {
            _failoverAdopting = false;
            UpdateAutoServerLine();
        }
    }
}
