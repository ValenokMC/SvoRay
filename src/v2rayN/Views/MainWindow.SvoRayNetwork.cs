using System.Net.NetworkInformation;

namespace v2rayN.Views;

/// <summary>Reconnects TUN after the computer moved to another network (<see cref="SvoRayNetworkChange"/>).</summary>
public partial class MainWindow
{
    /// <summary>Waits until the addresses have settled: a new Wi-Fi raises several events in a row.</summary>
    private DispatcherTimer? _networkTimer;

    /// <summary>The local address the running core sends from; null when it had none at connect.</summary>
    private string? _networkBoundAddress;

    private string? _networkTried;
    private bool _networkReconnecting;

    private void InitNetworkWatch()
    {
        _networkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _networkTimer.Tick += async (_, _) =>
        {
            _networkTimer.Stop();
            await ReconnectIfNetworkChangedAsync();
        };
        NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
        Closed += (_, _) => NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
    }

    private void OnNetworkAddressChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(RestartNetworkTimer);

    private void RestartNetworkTimer()
    {
        _networkTimer?.Stop();
        _networkTimer?.Start();
    }

    private bool IsTunConnected => _lastConnectionState == ESvoRayConnectionState.On
        && _config.SvoRayItem.Mode == ESvoRayMode.Tun
        && _config.TunModeItem.EnableTun;

    /// <summary>Called on every state change, before the state is shown.</summary>
    private void UpdateNetworkWatch(ESvoRayConnectionState previous)
    {
        if (!IsTunConnected || previous == ESvoRayConnectionState.On)
        {
            return;
        }
        // The config builder leaves an address out that is not this computer's (any more): the
        // core then runs without one.
        var address = _config.CoreBasicItem.SendThrough;
        _networkBoundAddress = address.IsNotEmpty() && Utils.IsLocalIP(address) ? address : null;
        RestartNetworkTimer();
    }

    private async Task ReconnectIfNetworkChangedAsync()
    {
        if (_networkReconnecting || !IsTunConnected)
        {
            return;
        }
        _networkReconnecting = true;
        var holding = false;
        try
        {
            var current = await Task.Run(SvoRayNetworkChange.ReadLocalAddresses);
            if (!SvoRayNetworkChange.NeedsReconnect(_networkBoundAddress, current))
            {
                _networkTried = null;
                return;
            }
            var signature = SvoRayNetworkChange.Signature(current);
            if (!IsTunConnected || signature == _networkTried)
            {
                return;
            }
            _networkTried = signature;

            Logging.SaveLog("SvoRay network: the address the core was bound to is gone, reconnecting");
            // As on a mode switch: the kill switch stays up through the gap.
            _killSwitchHeld = holding = true;
            await ToggleConnectionAsync(false);
            await ToggleConnectionAsync(true, ESvoRayConnectStart.Unattended);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay network", ex);
        }
        finally
        {
            if (holding)
            {
                _killSwitchHeld = false;
                UpdateKillSwitch();
            }
            _networkReconnecting = false;
        }
    }
}
