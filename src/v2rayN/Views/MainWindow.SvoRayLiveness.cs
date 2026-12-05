using v2rayN.Views.SvoRay;

namespace v2rayN.Views;

/// <summary>
/// While connected, a light check every minute whether anything comes through the server in use
/// (<see cref="SvoRayLiveness"/>), whether or not the automatic server choice is on. It only
/// reports: after two failures in a row the home screen says so, with a way to reconnect or pick
/// another server, and the notice goes when a check goes through again. It never switches a
/// server; that is the automatic choice's job, and only for a subscription that turned it on.
/// Also the one-time offer of the RU set.
/// </summary>
public partial class MainWindow
{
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
        _livenessNoGatewayLogged = false;
        bnrLiveness.Hide();
    }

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
        bnrLiveness.PrimaryClicked += async (_, _) => await ReconnectFromNoticeAsync();
        bnrLiveness.SecondaryClicked += (_, _) => Navigate(SvoRayPageKey.Servers);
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
