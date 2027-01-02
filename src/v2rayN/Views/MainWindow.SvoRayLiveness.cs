using ServiceLib.Services;
using v2rayN.Views.SvoRay;

namespace v2rayN.Views;

/// <summary>
/// While connected, a light check every minute whether anything comes through the server in use
/// (<see cref="SvoRayLiveness"/>), whether or not the automatic server choice is on, and at once
/// when the core's own log shows many connections through the server failing
/// (<see cref="SvoRayCoreTrouble"/>). It only
/// reports: after two failures in a row the home screen says so, with a way to reconnect or pick
/// another server, and the notice goes when a check goes through again. It never switches a
/// server; that is the automatic choice's job, and only for a subscription that turned it on.
/// Also the one-time offer of the RU set.
/// </summary>
public partial class MainWindow
{
    private void UpdateWintunBanner()
    {
        if (_lastConnectionState != ESvoRayConnectionState.Error || ViewModel?.DriverRecovery is not { } recovery)
        {
            bnrWintun.Hide();
            return;
        }
        var reset = recovery == WintunRecovery.ShowReset;
        bnrWintun.Show(reset ? ResUI.SvoRayWintunStuck : ResUI.SvoRayWintunReboot, null,
            reset ? ResUI.SvoRayWintunReset : null, null);
    }

    private async void ResetWintunClicked(object? sender, EventArgs e)
    {
        try
        {
            if (ViewModel != null) await ViewModel.ResetWintunAsync();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("Wintun reset", ex);
        }
    }

    private readonly SvoRayLiveness _liveness = new();
    private bool _livenessChecking;
    private bool _livenessNoGatewayLogged;

    /// <summary>Whether a check may run now: the connection is up and not being changed.</summary>
    private bool LivenessCheckAllowed() =>
        _lastConnectionState == ESvoRayConnectionState.On
        && !_killSwitchHeld
        && togSvoRayConnect.IsEnabled
        && ViewModel?.BlReloadEnabled == true;

    /// <summary>
    /// One check through the running connection. Returns the delay in ms; 0 or less when it did
    /// not answer, and null when no check was made (no network at all, or not the moment).
    /// </summary>
    private async Task<int?> RunLivenessCheckAsync()
    {
        if (_livenessChecking || !LivenessCheckAllowed())
        {
            return null;
        }
        _livenessChecking = true;
        try
        {
            if (!await Task.Run(SvoRayConnectivity.HasGateway))
            {
                // No network: a failed request would say nothing about the server.
                if (!_livenessNoGatewayLogged)
                {
                    _livenessNoGatewayLogged = true;
                    Logging.SaveLog("SvoRay liveness: no network gateway, the check is paused");
                }
                return null;
            }
            _livenessNoGatewayLogged = false;
            var delay = await MeasureLiveAsync();
            // The connection may have changed while the request was out.
            if (!LivenessCheckAllowed())
            {
                return null;
            }
            RecordLiveness(delay > 0);
            return delay;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay liveness check", ex);
            return null;
        }
        finally
        {
            _livenessChecking = false;
        }
    }

    /// <summary>Feeds one result in and refreshes the notice when the state changed.</summary>
    private void RecordLiveness(bool answered)
    {
        var failuresBefore = _liveness.Failures;
        if (_liveness.Record(answered))
        {
            Logging.SaveLog(answered
                ? "SvoRay liveness: the server answers again"
                : $"SvoRay liveness: no response from the server ({_liveness.Failures} checks in a row)");
            _ = UpdateLivenessNoticeAsync();
        }
        else if (!answered && failuresBefore >= SvoRayLiveness.FailuresForNoResponse)
        {
            // Still down: the cause may have changed (a sign-in page was given by the network).
            _ = UpdateLivenessNoticeAsync();
        }
    }

    private void ResetLiveness()
    {
        _liveness.Reset();
        _coreTrouble.Reset();
        _livenessNoGatewayLogged = false;
        bnrLiveness.Hide();
    }

    #region Early check from the core's log

    private readonly SvoRayCoreTrouble _coreTrouble = new();
    private bool _earlyCheckRunning;

    /// <summary>
    /// The running core's lines go through <see cref="SvoRayCoreTrouble"/> as they arrive; when many
    /// connections through the server fail at once, the liveness check runs now
    /// (<see cref="RunEarlyLivenessCheckAsync"/>) instead of at its next minute.
    /// </summary>
    private void InitCoreTroubleWatch()
    {
        AppEvents.SvoRayCoreLineReceived
            .AsObservable()
            .Where(line => _coreTrouble.Feed(line, DateTime.UtcNow, () => SvoRayMetered.IsMetered))
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(async _ => await RunEarlyLivenessCheckAsync());
    }

    /// <summary>
    /// The check the minute timer would make, made now - and, when it fails once, a second one
    /// <see cref="SvoRayCoreTrouble.ConfirmDelay"/> later, since only two failures in a row count.
    /// Everything after it follows the usual rules (<see cref="CheckAutoLiveAsync"/>): the notice
    /// after two failures; with the automatic choice on, a round, its backoff and the rules of a
    /// move. Without the automatic choice nothing is ever switched.
    /// </summary>
    private async Task RunEarlyLivenessCheckAsync()
    {
        if (_earlyCheckRunning || _autoRoundRunning || !LivenessCheckAllowed())
        {
            return;
        }
        _earlyCheckRunning = true;
        try
        {
            Logging.SaveLog("SvoRay liveness: many connections through the server failed at once, checking now");
            await CheckAutoLiveAsync();
            if (_liveness.Failures is > 0 and < SvoRayLiveness.FailuresForNoResponse)
            {
                await Task.Delay(SvoRayCoreTrouble.ConfirmDelay);
                if (!_autoRoundRunning && LivenessCheckAllowed())
                {
                    await CheckAutoLiveAsync();
                }
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay liveness early check", ex);
        }
        finally
        {
            _earlyCheckRunning = false;
        }
    }

    #endregion Early check from the core's log

    private async Task UpdateLivenessNoticeAsync()
    {
        try
        {
            var state = _liveness.State;
            var hasGateway = true;
            bool? windowsInternet = null;
            if (state == ESvoRayLivenessState.NoResponse)
            {
                (hasGateway, windowsInternet) = await Task.Run(() => (SvoRayConnectivity.HasGateway(), SvoRayConnectivity.WindowsHasInternet()));
            }
            if (_liveness.State != state || _lastConnectionState != ESvoRayConnectionState.On)
            {
                if (_lastConnectionState != ESvoRayConnectionState.On)
                {
                    bnrLiveness.Hide();
                }
                return;
            }
            switch (SvoRayLiveness.HintFor(state, hasGateway, windowsInternet))
            {
                case ESvoRayLivenessHint.NoResponse:
                    bnrLiveness.Show(ResUI.SvoRayLivenessNoResponse, ResUI.SvoRayLivenessNoResponseHint,
                        ResUI.SvoRayLivenessReconnect, ResUI.SvoRayLivenessPickServer);
                    break;
                case ESvoRayLivenessHint.CaptivePortal:
                    bnrLiveness.Show(ResUI.SvoRayLivenessNoResponse, ResUI.SvoRayLivenessCaptivePortal, null, null);
                    break;
                default:
                    bnrLiveness.Hide();
                    break;
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay liveness notice", ex);
        }
    }

    private void InitLiveness()
    {
        bnrWintun.PrimaryClicked += ResetWintunClicked;
        bnrLiveness.PrimaryClicked += async (_, _) => await ReconnectFromNoticeAsync();
        bnrLiveness.SecondaryClicked += (_, _) => Navigate(SvoRayPageKey.Servers);
        InitCoreTroubleWatch();
    }

    /// <summary>The notice's "Reconnect": the same path as after a change of network, the kill switch held through the gap.</summary>
    private async Task ReconnectFromNoticeAsync()
    {
        if (_networkReconnecting || _lastConnectionState != ESvoRayConnectionState.On)
        {
            return;
        }
        _networkReconnecting = true;
        _killSwitchHeld = true;
        try
        {
            Logging.SaveLog("SvoRay liveness: reconnecting at the user's request");
            await ToggleConnectionAsync(false);
            await ToggleConnectionAsync(true, ESvoRayConnectStart.Unattended);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay liveness reconnect", ex);
        }
        finally
        {
            _killSwitchHeld = false;
            UpdateKillSwitch();
            _networkReconnecting = false;
        }
    }

    #region RU set offer

    private bool _russiaOfferShown;

    /// <summary>
    /// Once, when the routing list is empty (<see cref="SvoRayRussiaOffer.ShouldOffer"/>): asks
    /// whether Russian sites should go direct. Nothing changes without the accept.
    /// </summary>
    private async Task OfferRussiaSetAsync()
    {
        try
        {
            if (_russiaOfferShown || !IsVisible)
            {
                return;
            }
            var serverRouting = await SvoRayRoutingHandler.FindServerProfileAsync(_config) is not null;
            if (!SvoRayRussiaOffer.ShouldOffer(_config.SvoRayItem, serverRouting))
            {
                return;
            }
            _russiaOfferShown = true;
            bnrRussiaOffer.PrimaryClicked -= OnRussiaOfferAccepted;
            bnrRussiaOffer.SecondaryClicked -= OnRussiaOfferDismissed;
            bnrRussiaOffer.PrimaryClicked += OnRussiaOfferAccepted;
            bnrRussiaOffer.SecondaryClicked += OnRussiaOfferDismissed;
            bnrRussiaOffer.Show(ResUI.SvoRayRussiaOfferText, null, ResUI.SvoRayRussiaOfferAccept, ResUI.SvoRayRussiaOfferDismiss);
            // Asked once, even if the window closes before an answer.
            _config.SvoRayItem.RussiaSetOffered = true;
            await ConfigHandler.SaveConfig(_config);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay RU set offer", ex);
        }
    }

    private void OnRussiaOfferDismissed(object? sender, EventArgs e) => bnrRussiaOffer.Hide();

    private async void OnRussiaOfferAccepted(object? sender, EventArgs e)
    {
        bnrRussiaOffer.Hide();
        try
        {
            var maintained = await SvoRayRoutingHandler.DownloadRussiaListAsync();
            var settings = _config.SvoRayItem;
            if ((settings.RuleDomains ?? []).Count > 0)
            {
                // The user filled the list meanwhile: theirs stays.
                return;
            }
            // The flag was set when the offer was shown, so Accept is told it is the answer to it.
            var added = SvoRayRussiaOffer.Accept(settings, maintained);
            await ((ISvoRayRoutingHost)this).ApplyRoutingAsync(reloadCore: true);
            ShowStatus(string.Format(ResUI.SvoRayRussiaOfferDone, added), false);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay RU set accept", ex);
            ShowStatus(ResUI.SvoRayChangesSaveFailed, true);
        }
    }

    #endregion RU set offer
}
