using System.Net;
using MaterialDesignThemes.Wpf;
using ServiceLib.Services;
using v2rayN.Manager;
using v2rayN.Views.SvoRay;

namespace v2rayN.Views;

/// <summary>
/// "Automatically the fastest server" of a subscription (<see cref="SvoRayAutoServer"/>): the
/// rounds that measure its servers while connected, the move to a clearly faster one, the
/// "Auto" row of the home screen's selector with the line under it that names the server in use,
/// and the switch on the subscription's card (<see cref="ISvoRaySubscriptionActions.SetAutoFastestAsync"/>).
/// </summary>
public partial class MainWindow
{
    private DispatcherTimer? _autoRoundTimer;
    private DispatcherTimer? _autoLiveTimer;
    private CancellationTokenSource? _autoRoundCts;
    private bool _autoRoundRunning;
    private bool _autoFirstRoundDone;

    /// <summary>When the last automatic move happened (UTC), for <see cref="SvoRayAutoServer.MayMove"/>; reset on connect.</summary>
    private DateTime? _autoLastMoveUtc;

    /// <summary>Rounds in a row that found the server in use not answering and did not end in a move; they back off.</summary>
    private int _autoProbeFailures;

    private DateTime? _autoLastProbeUtc;
    private ESvoRayConnectionState _autoLastState = ESvoRayConnectionState.Off;

    /// <summary>The last delays measured, by server: the rounds' and the live checks' of the server in use.</summary>
    private readonly Dictionary<string, int> _autoDelays = [];

    /// <summary>The last round found no server of the subscription answering.</summary>
    private bool _autoNoneAnswered;

    /// <summary>
    /// A subscription with the automatic choice on, its servers that take part, the server in use,
    /// and which of the servers run on the other core (a move to one restarts the core).
    /// </summary>
    private sealed record AutoServerContext(ProfileItem Server, SubItem Sub, List<ProfileItem> Candidates,
        HashSet<string> OtherCoreIds)
    {
        /// <summary>The server in use and the servers its core can switch to in place.</summary>
        public List<ProfileItem> SameCore => Candidates.Where(p => !OtherCoreIds.Contains(p.IndexId)).ToList();

        public List<ProfileItem> OtherCore => Candidates.Where(p => OtherCoreIds.Contains(p.IndexId)).ToList();
    }

    /// <summary>The subscriptions for <c>WhenActivated</c>: the "Auto" row was picked, a manual pick turned it off.</summary>
    private IEnumerable<IDisposable> SubscribeAutoServer()
    {
        yield return ViewModel!.StatusBarViewModel.AutoServerRequested
            .AsObservable()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(async subId => await SetAutoServerAsync(subId, true, fromHome: true));
        yield return AppEvents.SvoRayAutoServerTurnedOff
            .AsObservable()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(_ =>
            {
                // Short enough for the title bar; the subscription is the one on screen.
                ShowStatus(ResUI.SvoRayAutoTurnedOffManual, false);
                UpdateAutoServerLine();
            });
        yield return SubscribeAutoFailover();
    }

    /// <summary>Called on every connection state change: rounds run only while connected.</summary>
    private void UpdateAutoServerState(ESvoRayConnectionState state)
    {
        var wasOn = _autoLastState == ESvoRayConnectionState.On;
        _autoLastState = state;
        if (state == ESvoRayConnectionState.On)
        {
            if (!wasOn)
            {
                _autoFirstRoundDone = false;
                _autoLastMoveUtc = null;
                _autoProbeFailures = 0;
                _autoLastProbeUtc = null;
                ResetLiveness();
                _ = RunAutoRoundLaterAsync(SvoRayAutoServer.FirstRoundDelay, AutoTrigger.Connect);
            }
            StartAutoTimers();
        }
        else
        {
            _autoRoundTimer?.Stop();
            _autoLiveTimer?.Stop();
            StopFailoverTimer();
            ResetLiveness();
            if (state is ESvoRayConnectionState.Off or ESvoRayConnectionState.Error)
            {
                _autoRoundCts?.Cancel();
            }
        }
        UpdateAutoServerLine();
    }

    private void StartAutoTimers()
    {
        if (_autoRoundTimer is null)
        {
            _autoRoundTimer = new DispatcherTimer { Interval = SvoRayAutoServer.RoundIntervalFor(SvoRayMetered.IsMetered) };
            _autoRoundTimer.Tick += async (_, _) =>
            {
                // A metered connection (a phone's hotspot) is measured a quarter as often.
                _autoRoundTimer!.Interval = SvoRayAutoServer.RoundIntervalFor(SvoRayMetered.IsMetered);
                await RunAutoRoundAsync(AutoTrigger.Timer);
            };
        }
        if (_autoLiveTimer is null)
        {
            _autoLiveTimer = new DispatcherTimer { Interval = SvoRayAutoServer.LiveCheckInterval };
            _autoLiveTimer.Tick += async (_, _) => await CheckAutoLiveAsync();
        }
        _autoRoundTimer.Start();
        _autoLiveTimer.Start();
        StartFailoverTimer();
    }

    private async Task RunAutoRoundLaterAsync(TimeSpan delay, AutoTrigger trigger, int attempt = 0)
    {
        await Task.Delay(delay);
        await RunAutoRoundAsync(trigger, attempt);
    }

    /// <summary>How often a round that met a reload or a mode change is tried again, and how far apart.</summary>
    private const int AutoRoundRetries = 5;

    private static readonly TimeSpan AutoRoundRetryDelay = TimeSpan.FromSeconds(3);

    /// <summary>What started a round; written to the log.</summary>
    private enum AutoTrigger
    {
        /// <summary>The connection came up.</summary>
        Connect,

        /// <summary>The 15-minute timer.</summary>
        Timer,

        /// <summary>The running connection stopped answering.</summary>
        Dead,

        /// <summary>The automatic choice was turned on while connected.</summary>
        Enabled,

        /// <summary>The check button on the "Auto" row, disconnected.</summary>
        Check,
    }

    /// <summary>
    /// Why a move may not happen now, or null when it may: connected, and no reload, mode switch,
    /// game mode or kill switch change half done. A round that finds a faster server while one
    /// is running leaves the move to the next round.
    /// </summary>
    private string? AutoSwitchBlocker()
    {
        return _lastConnectionState != ESvoRayConnectionState.On ? "not connected"
            : _killSwitchHeld ? "mode switch in progress"
            : !togGameMode.IsEnabled ? "game mode is being toggled"
            : !togSvoRayConnect.IsEnabled ? "connecting"
            : ViewModel?.BlReloadEnabled != true ? "reload in progress"
            : null;
    }

    /// <summary>One INFO line in the app's log: server names and delays, never an address.</summary>
    private static void LogAuto(string line) => Logging.SaveLog($"SvoRay auto server: {line}");

    /// <summary>The server in use, when its subscription has the automatic choice on; null otherwise.</summary>
    private static async Task<AutoServerContext?> GetAutoServerContextAsync()
    {
        var server = await ConfigHandler.GetDefaultServer(_config);
        if (server is null || server.Subid.IsNullOrEmpty())
        {
            return null;
        }
        var sub = await AppManager.Instance.GetSubItem(server.Subid);
        if (sub is not { AutoFastest: true })
        {
            return null;
        }
        ECoreType CoreTypeOf(ProfileItem profile) => AppManager.Instance.GetCoreType(profile, profile.ConfigType);
        var candidates = SvoRayAutoServer.Candidates(sub.Id, await AppManager.Instance.ProfileItems(sub.Id) ?? [],
            server, CoreTypeOf);
        return new AutoServerContext(server, sub, candidates, SvoRayAutoServer.OtherCoreIds(candidates, server, CoreTypeOf));
    }

    /// <summary>
    /// One round: measures every server of the subscription in use and moves to the one
    /// <see cref="SvoRayAutoServer.Decide"/> picks. Connected, it moves only when
    /// <see cref="AutoSwitchBlocker"/> allows, and holds a move for speed while a game is running
    /// (<see cref="SvoRayRunningGames"/>); disconnected, it runs only when the user asked (the
    /// check button on the "Auto" row) - otherwise SvoRay would reach the servers unasked.
    /// Each round logs one line per server and one with the decision: names and delays, never
    /// addresses. Returns the delay of the server in use afterwards; 0 or less when none answered.
    /// </summary>
    private async Task<int> RunAutoRoundAsync(AutoTrigger trigger, int attempt = 0)
    {
        // Taken before the first await: two rounds started together must not both run.
        if (_autoRoundRunning)
        {
            Postpone("another round is running");
            return 0;
        }
        _autoRoundRunning = true;
        CancellationTokenSource? cts = null;
        try
        {
            if (await GetAutoServerContextAsync() is not { } context)
            {
                return 0;
            }
            var connected = _lastConnectionState == ESvoRayConnectionState.On;
            var blocker = connected ? AutoSwitchBlocker()
                : trigger != AutoTrigger.Check ? "not connected"
                : _lastConnectionState != ESvoRayConnectionState.Off ? "connecting"
                : null;
            if (blocker is not null)
            {
                if (connected)
                {
                    Postpone(blocker);
                }
                else
                {
                    LogAuto($"round ({trigger}) skipped: {blocker}");
                }
                return 0;
            }
            if (connected && trigger is AutoTrigger.Timer or AutoTrigger.Dead
                && !SvoRayProbeBackoff.IsDue(_autoProbeFailures, _autoLastProbeUtc, DateTime.UtcNow,
                    await Task.Run(SvoRayConnectivity.HasGateway)))
            {
                // Failing probes back off (2, 4, 8, 15 min), and nothing is probed without a network.
                LogAuto($"round ({trigger}) skipped: backing off after {_autoProbeFailures} failed round(s), or no network gateway");
                return 0;
            }
            var currentId = context.Server.IndexId;
            if (context.Candidates.All(p => p.IndexId != currentId))
            {
                LogAuto($"round ({trigger}) skipped: the server in use does not take part (WireGuard or not valid)");
                return 0;
            }
            // The other core's servers are only a way out of a dead server: a round for them alone
            // runs only when the connection stopped answering, or the user asked.
            var sameCore = context.SameCore;
            var otherCore = context.OtherCore;
            if (sameCore.Count < 2 && (otherCore.Count == 0 || trigger is not (AutoTrigger.Dead or AutoTrigger.Check)))
            {
                _autoFirstRoundDone = true;
                LogAuto($"round ({trigger}) skipped: no other server the running core can switch to");
                return _autoDelays.GetValueOrDefault(currentId);
            }

            UpdateAutoServerLine();
            cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            _autoRoundCts = cts;
            var token = cts.Token;
            _autoLastProbeUtc = DateTime.UtcNow;
            var delays = await Task.Run(() => SvoRayAutoServerProbe.MeasureAsync(_config, sameCore, token));
            if (delays is null)
            {
                LogAuto($"round ({trigger}) skipped: a measurement is already running");
                return 0;
            }
            foreach (var (id, delay) in delays)
            {
                _autoDelays[id] = delay;
            }

            // A test core that could not start (its port taken by the Servers page's own test,
            // say) reports every server of its batch as silent. The server in use is not dead
            // while the running connection still answers through it, and a switch would cut
            // every open connection for nothing.
            if (connected && delays.GetValueOrDefault(currentId, -1) <= 0)
            {
                var live = await MeasureLiveAsync();
                // The live result is also a liveness check: two failures in a row, this one
                // included, are what lets a move away from the server in use happen.
                if (LivenessCheckAllowed())
                {
                    RecordLiveness(live > 0);
                }
                // With the core's failover the live check may have gone through a standby: it
                // speaks for the server in use only while the core uses that one.
                if (live > 0 && SvoRayServerInUse.Instance.StandbyInUseId is null)
                {
                    delays[currentId] = live;
                    _autoDelays[currentId] = live;
                }
            }

            var ids = context.Candidates.Select(p => p.IndexId).ToList();
            var firstRound = !connected || !_autoFirstRoundDone;
            var choice = SvoRayAutoServer.Decide(currentId, ids, delays, gameRunning: false, firstRound, context.OtherCoreIds);
            var otherCoreMeasured = false;
            if (choice.Decision == ESvoRayAutoDecision.NoneAnswers && otherCore.Count > 0
                && (!connected || _liveness.Failures >= SvoRayLiveness.FailuresForNoResponse))
            {
                // Nothing on the running core answers, the server in use included, and the
                // running connection failed its checks too (MayMove's rule for a dead server): the
                // other core's servers are measured now, and one that answers is moved to by a restart.
                var more = await Task.Run(() => SvoRayAutoServerProbe.MeasureAsync(_config, otherCore, token));
                if (more is not null)
                {
                    otherCoreMeasured = true;
                    foreach (var (id, delay) in more)
                    {
                        delays[id] = delay;
                        _autoDelays[id] = delay;
                    }
                    choice = SvoRayAutoServer.Decide(currentId, ids, delays, gameRunning: false, firstRound, context.OtherCoreIds);
                }
            }
            // A move for speed waits while a game is running; leaving a dead server never does.
            // Game mode itself holds nothing: it is usually left on for good.
            if (connected && choice.Reason == ESvoRayAutoReason.Faster
                && await Task.Run(() => SvoRayRunningGames.IsAnyRunning(_config.SvoRayItem.CustomGameFolders, DateTime.UtcNow)))
            {
                choice = SvoRayAutoServer.Decide(currentId, ids, delays, gameRunning: true, firstRound, context.OtherCoreIds);
            }
            // One noisy measurement must not move the server, and moves keep a minimum distance.
            var heldBack = false;
            if (connected && !SvoRayAutoServer.MayMove(choice, _liveness.Failures, _autoLastMoveUtc, DateTime.UtcNow, out var heldWhy))
            {
                LogAuto($"round ({trigger}): move to a better server held: {heldWhy}");
                choice = new SvoRayAutoChoice(ESvoRayAutoDecision.Keep, currentId, choice.CurrentDelay, choice.CurrentDelay,
                    ESvoRayAutoReason.MoveHeld);
                heldBack = true;
            }
            _autoFirstRoundDone = true;
            _autoNoneAnswered = choice.Decision == ESvoRayAutoDecision.NoneAnswers;

            foreach (var candidate in context.Candidates)
            {
                var otherCoreServer = context.OtherCoreIds.Contains(candidate.IndexId);
                if (otherCoreServer && !otherCoreMeasured)
                {
                    continue;
                }
                var delay = delays.GetValueOrDefault(candidate.IndexId, -1);
                LogAuto($"  {DisplayNameOf(candidate)}: {(delay > 0 ? $"{delay} ms" : "no answer")}"
                    + (candidate.IndexId == currentId ? " (in use)" : otherCoreServer ? " (other core)" : string.Empty));
            }
            var summary = $"round ({trigger}{(firstRound ? ", first" : string.Empty)}): in use {DisplayNameOf(context.Server)} "
                + (choice.CurrentDelay > 0 ? $"{choice.CurrentDelay} ms" : "no answer") + "; ";

            if (choice is { Decision: ESvoRayAutoDecision.Switch, ServerId: { } target })
            {
                var name = DisplayNameOf(context.Candidates.FirstOrDefault(p => p.IndexId == target));
                // Measuring and the checks after it took seconds: the user may have picked a
                // server, a subscription refresh may have replaced the servers, or the
                // connection may have changed. All of it is checked again right before the move.
                var now = await GetAutoServerContextAsync();
                var notNow = now?.Server.IndexId != currentId ? "the server in use changed while measuring"
                    : now.Candidates.All(p => p.IndexId != target) ? "the server is no longer in the subscription"
                    : connected != (_lastConnectionState == ESvoRayConnectionState.On) ? "the connection changed while measuring"
                    : connected ? AutoSwitchBlocker()
                    : _lastConnectionState != ESvoRayConnectionState.Off ? "connecting"
                    : null;
                if (notNow is not null)
                {
                    LogAuto(summary + $"not switched to {name} ({choice.Delay} ms): not allowed now: {notNow}");
                    return choice.CurrentDelay;
                }
                LogAuto(summary + $"switched to {name} ({choice.Delay} ms): "
                    + (choice.Reason == ESvoRayAutoReason.CurrentDead ? "the server in use did not answer" : "clearly faster")
                    + (context.OtherCoreIds.Contains(target)
                        ? "; no server of the running core answered, so the core restarts for this one"
                        : string.Empty));
                await ViewModel!.ProfilesViewModel.SetDefaultServer(target, automatic: true);
                _autoLastMoveUtc = DateTime.UtcNow;
                _autoProbeFailures = 0;
                _liveness.Reset();
                // The old server's failing connections say nothing about the new one.
                _coreTrouble.Reset();
                bnrLiveness.Hide();
                if (connected && _config.SvoRayItem.KillSwitch)
                {
                    // The kill switch's allowance for "the VPN server" follows the server in use.
                    _ = SvoRayService.ResolveServerAddressesAsync(_config);
                }
                ShowStatus(choice.Reason == ESvoRayAutoReason.CurrentDead && connected
                    ? string.Format(ResUI.SvoRayAutoSwitchedFromDead, name, choice.Delay)
                    : string.Format(ResUI.SvoRayAutoSwitched, name, choice.Delay), false);
                return choice.Delay;
            }

            if (connected && !heldBack)
            {
                // A round that found the server in use answering ends the backoff; one that
                // found it silent and moved nowhere makes the next probe wait longer.
                _autoProbeFailures = choice.CurrentDelay > 0 ? 0 : _autoProbeFailures + 1;
            }

            var gainShare = firstRound ? SvoRayAutoServer.FirstRoundMinGainShare : SvoRayAutoServer.MinGainShare;
            var gainMs = firstRound ? SvoRayAutoServer.FirstRoundMinGainMs : SvoRayAutoServer.MinGainMs;
            LogAuto(summary + choice.Reason switch
            {
                ESvoRayAutoReason.AlreadyFastest => "kept: already the fastest",
                ESvoRayAutoReason.GameRunning => "kept: a game is running",
                ESvoRayAutoReason.NoneAnswers => "kept: no server answered",
                ESvoRayAutoReason.NotTakingPart => "kept: the server in use does not take part",
                ESvoRayAutoReason.MoveHeld => "kept: a move is held back (see above)",
                _ => $"kept: margin not reached (needs {gainShare * 100:0}% and {gainMs} ms faster)",
            });
            if (_autoNoneAnswered && trigger == AutoTrigger.Check)
            {
                ShowStatus(ResUI.SvoRayAutoNoneAnswered, true);
            }
            return choice.CurrentDelay;
        }
        catch (OperationCanceledException)
        {
            LogAuto($"round ({trigger}) cancelled");
            return 0;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay auto server round", ex);
            return 0;
        }
        finally
        {
            if (cts is not null)
            {
                if (ReferenceEquals(_autoRoundCts, cts))
                {
                    _autoRoundCts = null;
                }
                cts.Dispose();
            }
            _autoRoundRunning = false;
            UpdateAutoServerLine();
        }

        // A round the user is waiting for (on connect, on turning the choice on, after the
        // connection stopped answering) that meets a reload, a mode change or another round is
        // tried again shortly - the reload that turning the choice on started, say - rather than
        // at the next 15-minute tick. Timer rounds simply wait for the next tick.
        void Postpone(string reason)
        {
            if (trigger is AutoTrigger.Connect or AutoTrigger.Enabled or AutoTrigger.Dead && attempt < AutoRoundRetries)
            {
                LogAuto($"round ({trigger}) postponed: {reason}");
                _ = RunAutoRoundLaterAsync(AutoRoundRetryDelay, trigger, attempt + 1);
                return;
            }
            LogAuto($"round ({trigger}) skipped: {reason}");
        }
    }

    /// <summary>
    /// Once a minute while connected, one request through the running connection
    /// (<see cref="RunLivenessCheckAsync"/>), whether or not the automatic choice is on; the
    /// result feeds the "no response" notice. For a subscription with the automatic choice on, when
    /// it fails <see cref="SvoRayLiveness.FailuresForNoResponse"/> times in a row, the server in
    /// use has most likely stopped answering, and a round runs at once instead of in up to
    /// 15 minutes (subject to <see cref="SvoRayProbeBackoff"/>). Without the automatic choice
    /// nothing is ever switched: the notice is all there is.
    /// </summary>
    private async Task CheckAutoLiveAsync()
    {
        if (_autoRoundRunning)
        {
            return;
        }
        try
        {
            if (await RunLivenessCheckAsync() is not { } delay)
            {
                return;
            }
            var context = await GetAutoServerContextAsync();
            if (delay > 0)
            {
                if (context is not null)
                {
                    _autoDelays[context.Server.IndexId] = delay;
                    UpdateAutoServerLine();
                }
                return;
            }
            if (SvoRayAutoServer.ShouldRunDeadRound(context is not null, _liveness.Failures, _autoProbeFailures,
                _autoLastProbeUtc, DateTime.UtcNow, await Task.Run(SvoRayConnectivity.HasGateway)))
            {
                LogAuto($"the running connection did not answer {_liveness.Failures} times in a row");
                await RunAutoRoundAsync(AutoTrigger.Dead);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay auto server live check", ex);
        }
    }

    /// <summary>The delay of the running connection: a request through the core's local port.</summary>
    private static async Task<int> MeasureLiveAsync()
    {
        var port = AppManager.Instance.GetLocalPort(EInboundProtocol.socks);
        return await ConnectionHandler.GetRealPingTime(new WebProxy($"socks5://{Global.Loopback}:{port}"));
    }

    /// <summary>
    /// Turns the automatic choice of subscription <paramref name="subId"/> on or off - from its
    /// card, or (<paramref name="fromHome"/>) because its "Auto" row was picked. Turned on while
    /// another subscription's server is in use, it moves to this subscription's fastest known
    /// server; connected, it measures them all at once.
    /// </summary>
    private async Task<bool> SetAutoServerAsync(string subId, bool enabled, bool fromHome)
    {
        if (ViewModel is not { } viewModel)
        {
            return false;
        }
        try
        {
            if (await AppManager.Instance.GetSubItem(subId) is not { } sub)
            {
                return false;
            }
            var current = await ConfigHandler.GetDefaultServer(_config);
            var inUse = current?.Subid == subId;
            if (sub.AutoFastest == enabled && (!enabled || inUse || !fromHome))
            {
                // Showing the row again after a refresh is not a new choice.
                UpdateAutoServerLine();
                return true;
            }

            if (sub.AutoFastest != enabled && !await SvoRayAutoServer.SetEnabledAsync(subId, enabled))
            {
                throw new InvalidOperationException("the subscription was not updated");
            }
            LogAuto($"auto turned {(enabled ? "on" : "off")}: {(fromHome ? "an Auto row was selected (home screen or tray)" : "the subscription's card")}"
                + (enabled && !inUse ? ", another subscription's server was in use" : string.Empty));
            if (!enabled)
            {
                await viewModel.ProfilesViewModel.RefreshServers();
                ShowStatus(ResUI.SvoRayAutoOff, false);
                return true;
            }

            _autoNoneAnswered = false;
            if (!inUse && fromHome)
            {
                var candidates = SvoRayAutoServer.Candidates(subId, await AppManager.Instance.ProfileItems(subId) ?? []);
                if (SvoRayAutoServer.InitialChoice(candidates, ProfileExManager.Instance.GetDelay) is { } initial)
                {
                    await viewModel.ProfilesViewModel.SetDefaultServer(initial, automatic: true);
                    inUse = true;
                    if (_lastConnectionState == ESvoRayConnectionState.On && _config.SvoRayItem.KillSwitch)
                    {
                        // The kill switch's allowance for "the VPN server" follows the server in use.
                        _ = SvoRayService.ResolveServerAddressesAsync(_config);
                    }
                }
            }
            else
            {
                await viewModel.ProfilesViewModel.RefreshServers();
            }
            ShowStatus(ResUI.SvoRayAutoOn, false);

            if (inUse && _lastConnectionState == ESvoRayConnectionState.On)
            {
                // At once, not at the next timer tick: the user wants the fastest now, with the
                // first round's smaller margins.
                _autoFirstRoundDone = false;
                _ = RunAutoRoundAsync(AutoTrigger.Enabled);
            }
            return true;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay auto server switch", ex);
            ShowStatus(ResUI.SvoRayAutoFailed, true);
            return false;
        }
        finally
        {
            UpdateAutoServerLine();
        }
    }

    /// <inheritdoc />
    Task<bool> ISvoRaySubscriptionActions.SetAutoFastestAsync(string subId, bool enabled)
        => SetAutoServerAsync(subId, enabled, fromHome: false);

    /// <summary>
    /// The check button on the "Auto" row while disconnected: measures the subscription's servers
    /// and picks the fastest, then shows its delay in the button.
    /// </summary>
    private async Task CheckAutoServersAsync()
    {
        btnCheckPing.IsEnabled = false;
        icoCheckPing.Kind = PackIconKind.TimerSandEmpty;
        icoCheckPing.Foreground = SvoRayPalette.TextSecondary;
        txtCheckPing.Text = ResUI.SvoRayChecking;
        txtCheckPing.Foreground = SvoRayPalette.TextSecondary;
        try
        {
            var delay = await RunAutoRoundAsync(AutoTrigger.Check);
            if (delay <= 0)
            {
                ShowPingFailure(ResUI.SvoRayNoResponse);
                return;
            }
            icoCheckPing.Kind = PackIconKind.SpeedometerMedium;
            txtCheckPing.Text = string.Format(ResUI.SvoRayMilliseconds, delay);
            var brush = SvoRayPalette.ForDelay(delay);
            txtCheckPing.Foreground = brush;
            icoCheckPing.Foreground = brush;
        }
        finally
        {
            btnCheckPing.IsEnabled = _lastConnectionState is ESvoRayConnectionState.Off or ESvoRayConnectionState.On;
        }
    }

    /// <summary>
    /// The line under the selector while its "Auto" row is selected: which server is in use and
    /// its last delay, that a round is measuring, or that none answered.
    /// </summary>
    private async void UpdateAutoServerLine()
    {
        try
        {
            if (cmbSimpleServers.SelectedItem is not SimpleServerItem { IsAuto: true } row)
            {
                txtAutoServer.Visibility = Visibility.Collapsed;
                return;
            }
            if (_autoRoundRunning)
            {
                ShowAutoServerLine(ResUI.SvoRayAutoMeasuring, SvoRayPalette.TextSecondary);
                return;
            }
            var server = await ConfigHandler.GetDefaultServer(_config);
            if (server is null || server.Subid != row.SubId || !ReferenceEquals(cmbSimpleServers.SelectedItem, row))
            {
                txtAutoServer.Visibility = Visibility.Collapsed;
                return;
            }
            var name = DisplayNameOf(server);
            // The core moved to a standby on its own; SvoRay takes it over in a moment.
            if (SvoRayServerInUse.Instance.StandbyInUseId is { } standbyId
                && await AppManager.Instance.GetProfileItem(standbyId) is { } standby)
            {
                ShowAutoServerLine(string.Format(ResUI.SvoRayAutoStandbyNow, DisplayNameOf(standby), name),
                    SvoRayPalette.Warning);
                return;
            }
            if (_autoNoneAnswered)
            {
                ShowAutoServerLine(string.Format(ResUI.SvoRayAutoNoneAnswers, name), SvoRayPalette.Warning);
                return;
            }
            var delay = _autoDelays.GetValueOrDefault(server.IndexId);
            if (delay <= 0)
            {
                delay = ProfileExManager.Instance.GetDelay(server.IndexId);
            }
            ShowAutoServerLine(delay > 0
                ? string.Format(ResUI.SvoRayAutoNow, name, delay)
                : string.Format(ResUI.SvoRayAutoNowNoDelay, name), SvoRayPalette.TextMuted);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay auto server line", ex);
        }
    }

    private void ShowAutoServerLine(string text, System.Windows.Media.Brush brush)
    {
        txtAutoServer.Text = text;
        txtAutoServer.Foreground = brush;
        txtAutoServer.Visibility = Visibility.Visible;
    }

    /// <summary>The server's name as the open list shows it: without its flag, never its address.</summary>
    private static string DisplayNameOf(ProfileItem? server)
    {
        if (server is null)
        {
            return string.Empty;
        }
        var name = server.Remarks.IsNullOrEmpty() ? $"[{server.ConfigType}]" : server.Remarks;
        return SvoRayFlag.Split(name).Text;
    }

    /// <summary>
    /// The server a row of the selector stands for: an "Auto" row is the server its choice is
    /// using, the one in the config.
    /// </summary>
    private string? ProfileIdOf(ComboItem? row)
    {
        return row is SimpleServerItem { IsAuto: true } ? _config.IndexId : row?.ID;
    }
}
