using System.Net.NetworkInformation;
using Microsoft.Win32;
using v2rayN.Manager;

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

    /// <summary>The other VPNs the user was told about this session, so each is told once.</summary>
    private readonly HashSet<string> _foreignVpnNoticed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Once per other VPN and session, in TUN: that VPN's adapter holds the best route, so
    /// SvoRay's traffic goes through it too (<see cref="SvoRayOutboundAdapter"/>).
    /// </summary>
    private void ShowForeignVpnNoticeOnce(string? vpn)
    {
        if (vpn.IsNullOrEmpty() || _config.SvoRayItem.Mode != ESvoRayMode.Tun || !_foreignVpnNoticed.Add(vpn))
        {
            return;
        }
        Logging.SaveLog($"SvoRay network: another VPN's adapter ({vpn}) holds the default route");
        ShowNotice(string.Format(ResUI.SvoRayForeignVpnRoute, vpn), ESvoRayNoticeKind.Warning);
    }

    /// <summary>
    /// Once after an upgrade moved LAN access to a port of its own with a password
    /// (<see cref="SvoRayItem.LanAccessNoticePending"/>): the other devices need the new port and
    /// password, so they are shown in a dialog that waits to be read, not a passing notice.
    /// </summary>
    private void ShowLanAccessNoticeWhenVisible()
    {
        if (!_config.SvoRayItem.LanAccessNoticePending)
        {
            return;
        }
        if (!IsVisible)
        {
            DependencyPropertyChangedEventHandler? shown = null;
            shown = (_, _) =>
            {
                if (IsVisible)
                {
                    IsVisibleChanged -= shown;
                    ShowLanAccessNoticeWhenVisible();
                }
            };
            IsVisibleChanged += shown;
            return;
        }
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () =>
        {
            if (!_config.SvoRayItem.LanAccessNoticePending)
            {
                return;
            }
            _config.SvoRayItem.LanAccessNoticePending = false;
            var inbound = _config.Inbound.First();
            UI.Show(string.Format(ResUI.SvoRayLanAccessMigrated, SvoRayLanAccess.Port(inbound), inbound.User, inbound.Pass));
            await ConfigHandler.SaveConfig(_config);
        });
    }

    private void InitNetworkWatch()
    {
        _networkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _networkTimer.Tick += async (_, _) =>
        {
            _networkTimer.Stop();
            await RefreshServerAddressesAsync();
            await ReconnectIfNetworkChangedAsync();
        };
        NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Closed += (_, _) =>
        {
            NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        };
    }

    /// <summary>
    /// After sleep the network comes back some seconds late, often with another address, and the
    /// core's sockets are dead. Looked at again once Windows has had time to bring it up: the
    /// same check as for a change of network, which reconnects only when the core's address is gone.
    /// </summary>
    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume)
        {
            return;
        }
        Dispatcher.BeginInvoke(async () =>
        {
            Logging.SaveLog("SvoRay power: resumed from sleep, checking the network");
            await Task.Delay(SvoRayNetworkChange.ResumeSettleDelay);
            _networkTried = null;
            RestartNetworkTimer();
            await RefreshServerAddressesAsync();
        });
    }

    private void OnNetworkAddressChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(RestartNetworkTimer);

    private void RestartNetworkTimer()
    {
        _networkTimer?.Stop();
        _networkTimer?.Start();
    }

    private bool _addressesRefreshing;

    /// <summary>
    /// After a change of network the server's name may lead to other addresses than the ones the
    /// kill switch was given, and the lookup at connect may have found none. Looked up again
    /// (the same resolver chain, the last answer kept when nothing is found); the kill switch's
    /// timer then picks the result up. Only while the kill switch or TUN needs the addresses.
    /// </summary>
    private async Task RefreshServerAddressesAsync()
    {
        if (_addressesRefreshing
            || !MainWindowViewModel.IsSvoRayConnectionRequested(_config)
            || !(_config.SvoRayItem.KillSwitch || _config.SvoRayItem.Mode == ESvoRayMode.Tun))
        {
            return;
        }
        _addressesRefreshing = true;
        try
        {
            var before = SvoRayServerAddresses.Current;
            var after = await Task.Run(() => SvoRayService.ResolveServerAddressesAsync(_config, refresh: true));
            if (!before.Order().SequenceEqual(after.Order()))
            {
                Logging.SaveLog($"SvoRay network: the server's addresses changed ({before.Count} before, {after.Count} now)");
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay network: refreshing the server's addresses", ex);
        }
        finally
        {
            _addressesRefreshing = false;
        }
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
            string signature;
            if (SvoRayNetworkChange.NeedsReconnect(_networkBoundAddress, current))
            {
                signature = SvoRayNetworkChange.Signature(current);
                if (!IsTunConnected || signature == _networkTried)
                {
                    return;
                }
                _networkTried = signature;
                Logging.SaveLog("SvoRay network: the address the core was bound to is gone, reconnecting");
            }
            else
            {
                // The bound address is still there. Windows may prefer another network now
                // (Ethernet plugged in while Wi-Fi is up), and another VPN may have come up.
                var adapters = (await Task.Run(SvoRayService.ReadAdapters)).Select(a => a.Adapter).ToList();
                ShowForeignVpnNoticeOnce(SvoRayOutboundAdapter.ForeignVpnHoldingDefaultRoute(adapters));
                if (SvoRayOutboundAdapter.BetterThanBound(adapters, _networkBoundAddress) is not { } better)
                {
                    _networkTried = null;
                    return;
                }
                // Tried once per set of addresses: should the reconnect bind to the same adapter
                // again, it is not repeated until the network changes.
                signature = $"better:{better.Name}:{SvoRayNetworkChange.Signature(current)}";
                if (!IsTunConnected || signature == _networkTried)
                {
                    return;
                }
                if (await Task.Run(() => SvoRayRunningGames.IsAnyRunning(_config.SvoRayItem.CustomGameFolders, DateTime.UtcNow)))
                {
                    // A reconnect would end the match; the core stays on the network it has.
                    Logging.SaveLog("SvoRay network: a network with a lower metric is up, not moving while a game is running");
                    return;
                }
                _networkTried = signature;
                Logging.SaveLog($"SvoRay network: a network with a lower metric is up ({better.Type}), reconnecting to use it");
            }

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
