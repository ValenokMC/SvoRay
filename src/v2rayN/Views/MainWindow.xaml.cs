using System.Net;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MaterialDesignThemes.Wpf;
using ServiceLib.Handler.Fmt;
using ServiceLib.Handler.SysProxy;
using ServiceLib.Services;
using v2rayN.Base;
using v2rayN.Manager;

namespace v2rayN.Views;

public partial class MainWindow
{
    // The two window shapes live in SvoRayWindowLayout (ServiceLib), where their arithmetic is tested.
    private const double SimpleMaxWidth = SvoRayWindowLayout.SimpleMaxWidth;

    /// <summary>
    /// How long the old screen takes to fade out and the new one to fade in on a mode switch.
    /// Short on purpose: long enough to hide the resize, short enough not to feel like a wait.
    /// </summary>
    private static readonly Duration ModeFadeOut = new(TimeSpan.FromMilliseconds(110));

    private static readonly Duration ModeFadeIn = new(TimeSpan.FromMilliseconds(160));

    private const long MaxConfigFileBytes = 256 * 1024;

    private static Config _config;
    private readonly SingleReplaceableDisposable _layoutBindingsDisposable = new();
    private CheckUpdateView? _checkUpdateView;
    private BackupAndRestoreView? _backupAndRestoreView;

    /// <summary>
    /// Set when the user explicitly asked for "add or replace" while profiles already exist,
    /// so the import form stays open until it succeeds or is cancelled.
    /// </summary>
    private bool _importFormPinned;

    /// <summary>Whether the open import form replaces the current source or adds another one.</summary>
    private bool _importReplaces;

    /// <summary>The newer release the last check found; null until a check has found one.</summary>
    private SvoRayRelease? _availableRelease;

    private bool _appUpdateBusy;

    /// <summary>Rechecks for a SvoRay release while the app keeps running.</summary>
    private DispatcherTimer? _appUpdateTimer;

    /// <summary>An automatic check found a release the user has not been asked about yet.</summary>
    private bool _appUpdateOfferPending;

    /// <summary>Re-checks forwarding on the physical adapter while TUN is connected.</summary>
    private DispatcherTimer? _forwardingTimer;

    /// <summary>Keeps the kill switch filters current: the tunnel adapter comes and goes with the core.</summary>
    private DispatcherTimer? _killSwitchTimer;

    /// <summary>Notices a core that exited on its own while the screen shows "connected".</summary>
    private DispatcherTimer? _coreWatchTimer;

    /// <summary>Holds the kill switch up across a mode switch, which disconnects and reconnects.</summary>
    private bool _killSwitchHeld;

    private DispatcherTimer? _simpleStatusTimer;

    /// <summary>Profile the running check belongs to; null when no check is in flight.</summary>
    private string? _pingIndexId;

    private DispatcherTimer? _pingTimeoutTimer;

    private ESvoRayConnectionState _lastConnectionState = ESvoRayConnectionState.Off;
    private bool _hasServerRouting;

    /// <summary>Set while the mode radio buttons are being set from the config rather than by the user.</summary>
    private bool _suppressModeEvents;

    /// <summary>Prevents restoring the saved language from being treated as a user change.</summary>
    private bool _suppressLanguageEvents;

    private Size? _simpleSize;
    private Size? _advancedSize;

    private ESvoRayConnectionState _trayState = ESvoRayConnectionState.Off;

    public MainWindow()
    {
        InitializeComponent();

        _config = AppManager.Instance.Config;
        ThreadPool.RegisterWaitForSingleObject(App.ProgramStarted, OnProgramStarted, null, -1, false);

        App.Current.SessionEnding += Current_SessionEnding;
        Closing += MainWindow_Closing;
        PreviewKeyDown += MainWindow_PreviewKeyDown;
        menuSettingsSetUWP.Click += MenuSettingsSetUWP_Click;
        menuPromotion.Click += MenuPromotion_Click;
        menuClose.Click += MenuClose_Click;
        menuCheckUpdate.Click += MenuCheckUpdate_Click;
        btnNewUpdate.Click += MenuCheckUpdate_Click;
        menuBackupAndRestore.Click += MenuBackupAndRestore_Click;
        btnAdvancedMode.Click += (_, _) => ShowAdvancedMode();
        btnSimpleMode.Click += (_, _) => ShowSimpleMode();
        btnImportSubscriptionSimple.Click += BtnImportSubscriptionSimple_Click;
        btnImportFileSimple.Click += BtnImportFileSimple_Click;
        rdoImportLink.Checked += (_, _) => ShowImportKind(file: false);
        rdoImportFile.Checked += (_, _) => ShowImportKind(file: true);
        DataObject.AddPastingHandler(txtSubscriptionUrl, TxtSubscriptionUrl_Pasting);
        btnUpdateSubscriptions.Click += BtnUpdateSubscriptions_Click;
        btnAddSource.Click += BtnAddSource_Click;
        btnAppUpdate.Click += BtnAppUpdate_Click;
        iconProxyHelp.ToolTipOpening += (_, _) => FitModeHint(iconProxyHelp);
        iconTunHelp.ToolTipOpening += (_, _) => FitModeHint(iconTunHelp);
        btnCheckPing.Click += BtnCheckPing_Click;
        btnSupport.Click += BtnSupport_Click;
        cmbSimpleServers.SelectionChanged += (_, e) =>
        {
            if (KeepSelectionOnServer(e))
            {
                return;
            }
            ResetPingResult();
            // The quota and the server rules belong to the selected server's subscription.
            _ = RefreshServerRoutingFlagAsync();
        };
        btnShowImport.Click += BtnShowImport_Click;
        btnCancelImport.Click += BtnCancelImport_Click;
        btnSimpleRouting.Click += BtnSimpleRouting_Click;
        togGameMode.Click += TogGameMode_Click;
        togKillSwitch.Click += TogKillSwitch_Click;
        togAutoStart.Click += TogAutoStart_Click;
        togSvoRayConnect.Click += TogSvoRayConnect_Click;
        rdoModeProxy.Checked += async (_, _) => await ApplyModeAsync(ESvoRayMode.Proxy);
        rdoModeTun.Checked += async (_, _) => await ApplyModeAsync(ESvoRayMode.Tun);
        rdoLanguageRu.Checked += async (_, _) => await ApplyLanguageAsync("ru");
        rdoLanguageEn.Checked += async (_, _) => await ApplyLanguageAsync("en");
        menuTrayToggle.Click += MenuTrayToggle_Click;
        menuShowWindow.Click += (_, _) => ShowHideWindow(true);
        menuTrayExit.Click += MenuTrayExit_Click;
        SourceInitialized += (_, _) => SvoRayService.ApplyWindowChrome(this);

        pbTheme.Content ??= new ThemeSettingView();

        this.WhenActivated(disposables =>
        {
            //servers
            this.BindCommand(ViewModel, vm => vm.AddVmessServerCmd, v => v.menuAddVmessServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddVlessServerCmd, v => v.menuAddVlessServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddShadowsocksServerCmd, v => v.menuAddShadowsocksServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddSocksServerCmd, v => v.menuAddSocksServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddHttpServerCmd, v => v.menuAddHttpServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddTrojanServerCmd, v => v.menuAddTrojanServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddHysteria2ServerCmd, v => v.menuAddHysteria2Server).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddTuicServerCmd, v => v.menuAddTuicServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddWireguardServerCmd, v => v.menuAddWireguardServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddAnytlsServerCmd, v => v.menuAddAnytlsServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddNaiveServerCmd, v => v.menuAddNaiveServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddMasqueServerCmd, v => v.menuAddMasqueServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddCustomServerCmd, v => v.menuAddCustomServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddCustomOutboundServerCmd, v => v.menuAddCustomOutboundServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddPolicyGroupServerCmd, v => v.menuAddPolicyGroupServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddProxyChainServerCmd, v => v.menuAddProxyChainServer).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddServerViaClipboardCmd, v => v.menuAddServerViaClipboard).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddServerViaScanCmd, v => v.menuAddServerViaScan).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.AddServerViaImageCmd, v => v.menuAddServerViaImage).DisposeWith(disposables);

            //sub
            this.BindCommand(ViewModel, vm => vm.SubSettingCmd, v => v.menuSubSetting).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.SubUpdateCmd, v => v.menuSubUpdate).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.SubUpdateViaProxyCmd, v => v.menuSubUpdateViaProxy).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.SubGroupUpdateCmd, v => v.menuSubGroupUpdate).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.SubGroupUpdateViaProxyCmd, v => v.menuSubGroupUpdateViaProxy).DisposeWith(disposables);

            //setting
            this.BindCommand(ViewModel, vm => vm.OptionSettingCmd, v => v.menuOptionSetting).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.RoutingSettingCmd, v => v.menuRoutingSetting).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.DNSSettingCmd, v => v.menuDNSSetting).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.FullConfigTemplateCmd, v => v.menuFullConfigTemplate).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.GlobalHotkeySettingCmd, v => v.menuGlobalHotkeySetting).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.RebootAsAdminCmd, v => v.menuRebootAsAdmin).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.ClearServerStatisticsCmd, v => v.menuClearServerStatistics).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.OpenTheFileLocationCmd, v => v.menuOpenTheFileLocation).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.RegionalPresetDefaultCmd, v => v.menuRegionalPresetsDefault).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.RegionalPresetRussiaCmd, v => v.menuRegionalPresetsRussia).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.RegionalPresetIranCmd, v => v.menuRegionalPresetsIran).DisposeWith(disposables);

            this.BindCommand(ViewModel, vm => vm.ReloadCmd, v => v.menuReload).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.BlReloadEnabled, v => v.menuReload.IsEnabled).DisposeWith(disposables);

            this.OneWayBind(ViewModel, vm => vm.BlNewUpdate, v => v.btnNewUpdate.Visibility).DisposeWith(disposables);

            _layoutBindingsDisposable.DisposeWith(disposables);

            this.WhenAnyValue(v => v.ViewModel.MainGirdOrientation)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(UpdateLayout)
                .DisposeWith(disposables);

            this.WhenAnyValue(v => v.ViewModel.StatusBarViewModel)
                .Subscribe(vm => ViewHost.Show(contentStatusBarView, vm))
                .DisposeWith(disposables);

            // The simple selector uses the uncapped list so large subscriptions stay usable.
            this.OneWayBind(ViewModel, vm => vm.StatusBarViewModel.SimpleServerList, v => v.cmbSimpleServers.ItemsSource).DisposeWith(disposables);
            this.Bind(ViewModel, vm => vm.StatusBarViewModel.SelectedServer, v => v.cmbSimpleServers.SelectedItem).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.StatusBarViewModel.HasSubscriptions, v => v.btnUpdateSubscriptions.Visibility).DisposeWith(disposables);
            this.WhenAnyValue(v => v.ViewModel.StatusBarViewModel.ConnectionState)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(UpdateSimpleConnectionState)
                .DisposeWith(disposables);
            this.WhenAnyValue(v => v.ViewModel.StatusBarViewModel.HasProfiles)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(UpdateSimpleImportState)
                .DisposeWith(disposables);

            ViewModel.StatusBarViewModel.ConnectToggleRequested
                .AsObservable()
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(async enable => await ToggleConnectionAsync(enable))
                .DisposeWith(disposables);

            //tray
            this.OneWayBind(ViewModel, vm => vm.StatusBarViewModel.SimpleServers, v => v.cmbTrayServers.ItemsSource).DisposeWith(disposables);
            this.Bind(ViewModel, vm => vm.StatusBarViewModel.SelectedServer, v => v.cmbTrayServers.SelectedItem).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.StatusBarViewModel.HasProfiles, v => v.menuTrayProfiles.Visibility).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.StatusBarViewModel.HasSubscriptions, v => v.menuTraySubUpdate.Visibility).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.StatusBarViewModel.SubUpdateCmd, v => v.menuTraySubUpdate).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.StatusBarViewModel.NotifyLeftClickCmd, v => v.tbNotify.LeftClickCommand).DisposeWith(disposables);

            this.WhenAnyValue(v => v.ViewModel.StatusBarViewModel.ConnectionState)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(ApplyTrayState)
                .DisposeWith(disposables);

            // Registered here, not in StatusBarView: that view only exists in advanced mode,
            // so in simple mode this interaction previously had no handler at all.
            ViewModel.StatusBarViewModel.DispatcherRefreshIconInteraction.RegisterHandler(interaction =>
            {
                Application.Current?.Dispatcher.Invoke(() => ApplyTrayState(_trayState), DispatcherPriority.Normal);
                interaction.SetOutput(RxVoid.Default);
            }).DisposeWith(disposables);

            // Fallback for the notice stream, same reason as the tray interaction above.
            // MsgView registers the real handler, but it is the content of a tab inside the
            // collapsed AdvancedPanel: WPF does not create the content of an unselected tab, so
            // in simple mode nothing is registered. HandleSafe no longer throws for that, but it
            // logs the UnhandledInteractionException with its stack trace for every batch.
            // MsgViewModel flushes only while it is activated, which MsgView does, so this should
            // stay idle; it is here so no activation without the view can fill the log. ReactiveUI
            // invokes handlers in reverse registration order, so once MsgView appears its handler
            // runs first and this one never sees the message. Simple mode drops the text on
            // purpose - the stream carries v2rayN diagnostics including the running server address.
            ViewModel.MsgViewModel.ShowMsgInteraction.RegisterHandler(interaction =>
            {
                interaction.SetOutput(RxVoid.Default);
            }).DisposeWith(disposables);

            ViewModel.ReadTextFromClipboardInteraction.RegisterHandler(interaction =>
            {
                var clipboardData = WindowsUtils.GetClipboardData();
                interaction.SetOutput(clipboardData);
            }).DisposeWith(disposables);

            ViewModel.ScanScreenInteraction.RegisterHandler(interaction =>
            {
                ShowHideWindow(false);
                if (Application.Current?.MainWindow is { } window)
                {
                    var bytes = QRCodeWindowsUtils.CaptureScreen(window);
                    interaction.SetOutput(bytes);
                }
                ShowHideWindow(true);
            }).DisposeWith(disposables);

            ViewModel.BrowseImageFileInteraction.RegisterHandler(interaction =>
            {
                if (UI.OpenFileDialog(out var fileName, "PNG|*.png|All|*.*") != true)
                {
                    interaction.SetOutput(null);
                    return;
                }
                interaction.SetOutput(fileName);
            }).DisposeWith(disposables);

            ViewModel.ShowHideWindowInteraction.RegisterHandler(interaction =>
            {
                ShowHideWindow(interaction.Input);
                interaction.SetOutput(RxVoid.Default);
            }).DisposeWith(disposables);

            AppEvents.SendSnackMsgRequested
              .AsObservable()
              .ObserveOn(RxSchedulers.MainThreadScheduler)
              .Subscribe(async content => await DelegateSnackMsg(content))
              .DisposeWith(disposables);

            AppEvents.AppExitRequested
              .AsObservable()
              .ObserveOn(RxSchedulers.MainThreadScheduler)
              .Subscribe(_ => StorageUI())
              .DisposeWith(disposables);

            AppEvents.ShutdownRequested
             .AsObservable()
             .ObserveOn(RxSchedulers.MainThreadScheduler)
             .Subscribe(Shutdown)
             .DisposeWith(disposables);
        });

        var appVersion = typeof(MainWindow).Assembly.GetName().Version;
        var displayVersion = appVersion is null ? "dev" : $"{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}";
        Title = $"SvoRay · {displayVersion} · {(Utils.IsAdministrator() ? ResUI.SvoRayAdministrator : ResUI.SvoRayStandardMode)}";
        if (_config.UiItem.AutoHideStartup || App.StartedAtLogon)
        {
            WindowState = WindowState.Minimized;
        }

        if (!_config.GuiItem.EnableHWA)
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        }

        AddHelpMenuItem();
        WindowsManager.Instance.RegisterGlobalHotkey(_config, OnHotkeyHandler, null);

        InitSimpleMode();
        ShowAppUpdateState();
        Loaded += async (_, _) => await CheckAppUpdateOnStartupAsync();
        // Undo a change a crash left behind; a TUN that reconnects applies it again.
        _ = SvoRayForwarding.RestoreAsync(_config);
        // A connection kept from the last session comes back before the first state change, and
        // the kill switch has to be up before it does, not after.
        UpdateKillSwitch();
        if (_config.GuiItem.AutoRun)
        {
            _ = RefreshAutoStartTaskAsync();
        }
        if (App.StartedAtLogon)
        {
            Loaded += async (_, _) => await ConnectAtLogonAsync();
        }
    }

    /// <summary>
    /// Restores the stored simple-mode choices into the screen. The radio buttons raise Checked
    /// while this runs, so the handler is suppressed - otherwise restoring the saved mode would
    /// be read as the user changing it and would reconnect on startup.
    /// </summary>
    private void InitSimpleMode()
    {
        _suppressLanguageEvents = true;
        rdoLanguageRu.IsChecked = _config.UiItem.CurrentLanguage.Equals("ru", StringComparison.OrdinalIgnoreCase);
        rdoLanguageEn.IsChecked = rdoLanguageRu.IsChecked != true;
        _suppressLanguageEvents = false;

        _suppressModeEvents = true;
        rdoModeProxy.IsChecked = _config.SvoRayItem.Mode == ESvoRayMode.Proxy;
        rdoModeTun.IsChecked = _config.SvoRayItem.Mode == ESvoRayMode.Tun;
        _suppressModeEvents = false;

        UpdateRoutingSummary();
        UpdateGameModeView();
        togKillSwitch.IsChecked = _config.SvoRayItem.KillSwitch;
        togAutoStart.IsChecked = _config.GuiItem.AutoRun;
        _ = RefreshServerRoutingFlagAsync();
    }

    private void UpdateGameModeView()
    {
        togGameMode.IsChecked = _config.SvoRayItem.GameMode;
        txtGameModeState.Text = _config.SvoRayItem.GameMode ? ResUI.SvoRayGameModeOnShort : ResUI.SvoRayGameModeOffShort;
        // Games skip the system proxy on their own, so the switch only means something in TUN.
        togGameMode.Visibility = _config.SvoRayItem.Mode == ESvoRayMode.Tun ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Flips game mode and, on a live connection, rebuilds it at once: the core reads the
    /// routing profile at startup only, and a toggle that waits for the next connect would look
    /// like it does nothing.
    /// </summary>
    private async void TogGameMode_Click(object sender, RoutedEventArgs e)
    {
        var enable = togGameMode.IsChecked == true;
        togGameMode.IsEnabled = false;
        try
        {
            _config.SvoRayItem.GameMode = enable;
            await SvoRayRoutingHandler.ApplyAsync(_config);
            await ConfigHandler.SaveConfig(_config);
            await ViewModel.StatusBarViewModel.RefreshRoutingsMenu();
            if (_lastConnectionState is not ESvoRayConnectionState.Off)
            {
                await ViewModel.Reload();
            }
            ShowSimpleStatus(enable ? ResUI.SvoRayGameModeOn : ResUI.SvoRayGameModeOff, false);
            // A reload that ends in the same state raises no state change, so the tray icon
            // and the subtitle would keep showing the previous mode.
            ApplyTrayState(_trayState);
            UpdateSimpleConnectionState(_lastConnectionState);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay game mode", ex);
            _config.SvoRayItem.GameMode = !enable;
            ShowSimpleStatus(ResUI.SvoRayGameModeFailed, true);
        }
        finally
        {
            UpdateGameModeView();
            togGameMode.IsEnabled = true;
        }
    }

    private async Task ApplyLanguageAsync(string language)
    {
        if (_suppressLanguageEvents
            || _config.UiItem.CurrentLanguage.Equals(language, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var previous = _config.UiItem.CurrentLanguage;
        _config.UiItem.CurrentLanguage = language;
        try
        {
            await ConfigHandler.SaveConfig(_config);
            txtLanguageRestartNotice.Text = ResUI.SvoRayLanguageRestartNotice;
            txtLanguageRestartNotice.Foreground = SvoRayPalette.Warning;
            txtLanguageRestartNotice.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay language", ex);
            _config.UiItem.CurrentLanguage = previous;
            _suppressLanguageEvents = true;
            rdoLanguageRu.IsChecked = previous.Equals("ru", StringComparison.OrdinalIgnoreCase);
            rdoLanguageEn.IsChecked = rdoLanguageRu.IsChecked != true;
            _suppressLanguageEvents = false;
            txtLanguageRestartNotice.Text = ResUI.SvoRayLanguageSaveFailed;
            txtLanguageRestartNotice.Foreground = SvoRayPalette.Danger;
            txtLanguageRestartNotice.Visibility = Visibility.Visible;
        }
    }

    #region Event

    private void ShowAdvancedMode() => _ = SwitchModeAsync(simple: false);

    private void ShowSimpleMode() => _ = SwitchModeAsync(simple: true);

    /// <summary>Set while a mode switch runs, so a second click does not start another one.</summary>
    private bool _modeSwitching;

    /// <summary>
    /// Switches between the simple and the advanced screen without the jerk the plain swap had:
    /// the old screen fades out, the window takes its new size and place in one move while
    /// nothing is drawn on it, and the new screen fades in. Before, the advanced screen first
    /// showed squeezed into the phone-sized window, which then grew right, grew down and jumped
    /// to the centre, each step drawn on its own. Without client-area animations (a Windows
    /// setting) or with the window hidden or minimised, the switch is instant, still in one move.
    /// </summary>
    private async Task SwitchModeAsync(bool simple)
    {
        FrameworkElement from = simple ? AdvancedPanel : SimplePanel;
        FrameworkElement to = simple ? SimplePanel : AdvancedPanel;
        if (_modeSwitching || to.Visibility == Visibility.Visible)
        {
            return;
        }

        _modeSwitching = true;
        try
        {
            // Each mode keeps the size the user last left it at, for the session; a minimised or
            // maximised window gives the size it returns to, never its current one.
            if (NormalSize() is { } size)
            {
                if (simple)
                {
                    _advancedSize = size;
                }
                else
                {
                    _simpleSize = size;
                }
            }

            var animate = IsVisible && WindowState != WindowState.Minimized && SystemParameters.ClientAreaAnimation;
            if (animate)
            {
                await FadeAsync(from, 0, ModeFadeOut);
            }

            from.Visibility = Visibility.Collapsed;
            ResetOpacity(from);
            // The window shows through while the screens fade, so it takes the colour of the
            // screen that comes next: the advanced one can be light.
            Background = simple ? SvoRayPalette.Background : (Brush)FindResource("SvoRay.Brush.Background");
            to.Opacity = animate ? 0 : 1;
            to.Visibility = Visibility.Visible;
            ApplyWindowSize(simple);

            if (animate)
            {
                // The new screen is laid out at its final size before it starts to appear.
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
                await FadeAsync(to, 1, ModeFadeIn);
            }
            ResetOpacity(to);
        }
        finally
        {
            _modeSwitching = false;
        }
    }

    private static Task FadeAsync(UIElement element, double to, Duration duration)
    {
        var done = new TaskCompletionSource();
        var fade = new DoubleAnimation(to, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        fade.Completed += (_, _) => done.TrySetResult();
        element.BeginAnimation(OpacityProperty, fade);
        return done.Task;
    }

    /// <summary>Drops the animation that holds the opacity and leaves the element fully opaque.</summary>
    private static void ResetOpacity(UIElement element)
    {
        element.BeginAnimation(OpacityProperty, null);
        element.Opacity = 1;
    }

    /// <summary>
    /// Gives the window the shape of a mode (see <see cref="SvoRayWindowLayout"/>). The limits are
    /// loosened first, because the old mode's limits would clamp the new size on the way (the
    /// phone width cap on a desktop window). Then a normal window gets its new size and place in
    /// a single SetWindowPos, so Windows draws no in-between frame: no growing right, then down,
    /// then a jump to the centre. Last come the new mode's limits, which the new size already
    /// meets. A maximised or not yet shown window only gets the size it restores to.
    /// </summary>
    private void ApplyWindowSize(bool simple)
    {
        var work = SystemParameters.WorkArea;
        var saved = simple ? _simpleSize : _advancedSize;
        var bounds = SvoRayWindowLayout.For(simple, saved?.Width, saved?.Height,
            work.Left, work.Top, work.Width, work.Height);

        MaxWidth = double.PositiveInfinity;
        MinWidth = SvoRayWindowLayout.RelaxedMinWidth;
        MinHeight = SvoRayWindowLayout.RelaxedMinHeight;

        if (WindowState == WindowState.Normal)
        {
            MoveWindowAtOnce(bounds);
            // WPF's own properties are set to the same rectangle afterwards, which keeps them in
            // step; with the window already there they move nothing.
            Left = bounds.Left;
            Top = bounds.Top;
        }
        Width = bounds.Width;
        Height = bounds.Height;

        MinWidth = bounds.MinWidth;
        MinHeight = bounds.MinHeight;
        MaxWidth = bounds.MaxWidth;
    }

    private void MoveWindowAtOnce(SvoRayWindowBounds bounds)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || PresentationSource.FromVisual(this)?.CompositionTarget is not { } target)
        {
            return;
        }

        // WPF works in device-independent units, SetWindowPos in pixels of this monitor.
        var toDevice = target.TransformToDevice;
        SetWindowPos(hwnd, IntPtr.Zero,
            (int)Math.Round(bounds.Left * toDevice.M11), (int)Math.Round(bounds.Top * toDevice.M22),
            (int)Math.Round(bounds.Width * toDevice.M11), (int)Math.Round(bounds.Height * toDevice.M22),
            SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder);
    }

    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    private void UpdateSimpleImportState(bool hasProfiles)
    {
        var showImport = !hasProfiles || _importFormPinned;

        ImportStatePanel.Visibility = showImport ? Visibility.Visible : Visibility.Collapsed;
        ProfilesStatePanel.Visibility = showImport ? Visibility.Collapsed : Visibility.Visible;
        btnCancelImport.Visibility = hasProfiles ? Visibility.Visible : Visibility.Collapsed;

        if (!showImport)
        {
            ClearSubscriptionInput();
        }
    }

    /// <summary>
    /// Drops the pasted link from the UI as far as WPF practically allows, including the
    /// undo buffer, so a private subscription URL cannot be recovered from the form.
    /// </summary>
    private void ClearSubscriptionInput()
    {
        txtSubscriptionUrl.Clear();
        txtSubscriptionUrl.IsUndoEnabled = false;
        txtSubscriptionUrl.IsUndoEnabled = true;
        txtImportStatus.Text = string.Empty;
        txtImportStatus.Visibility = Visibility.Collapsed;
    }

    private void ShowImportError(string message)
    {
        txtImportStatus.Text = message;
        txtImportStatus.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Shows a short-lived status under the profile block. Simple mode deliberately does not
    /// use the shared snackbar, whose notices include the running server address.
    /// </summary>
    private void ShowSimpleStatus(string message, bool isError)
    {
        txtSimpleStatus.Text = message;
        txtSimpleStatus.Foreground = isError ? SvoRayPalette.Danger : SvoRayPalette.TextSecondary;
        bdSimpleStatus.Visibility = Visibility.Visible;

        _simpleStatusTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _simpleStatusTimer.Tick -= HideSimpleStatus;
        _simpleStatusTimer.Tick += HideSimpleStatus;
        _simpleStatusTimer.Stop();
        _simpleStatusTimer.Start();
    }

    private void HideSimpleStatus(object? sender, EventArgs e)
    {
        _simpleStatusTimer?.Stop();
        bdSimpleStatus.Visibility = Visibility.Collapsed;
    }

    private void BtnShowImport_Click(object sender, RoutedEventArgs e)
    {
        OpenImportForm(replace: true);
    }

    private void BtnAddSource_Click(object sender, RoutedEventArgs e)
    {
        OpenImportForm(replace: false);
    }

    /// <summary>
    /// One form for both: "Add" keeps every source and puts the new one next to them, "Replace"
    /// removes the source of the selected server once the new link has imported.
    /// </summary>
    private void OpenImportForm(bool replace)
    {
        _importReplaces = replace;
        txtImportTitle.Text = replace ? ResUI.SvoRayReplaceConnection : ResUI.SvoRayAddConnection;
        _importFormPinned = true;
        UpdateSimpleImportState(ViewModel?.StatusBarViewModel.HasProfiles == true);
        txtSubscriptionUrl.Focus();
    }

    private void BtnCancelImport_Click(object sender, RoutedEventArgs e)
    {
        _importFormPinned = false;
        UpdateSimpleImportState(ViewModel?.StatusBarViewModel.HasProfiles == true);
    }

    private async void BtnImportSubscriptionSimple_Click(object sender, RoutedEventArgs e)
    {
        var value = txtSubscriptionUrl.Text.TrimEx();
        if (value.IsNullOrEmpty())
        {
            ShowImportError(ResUI.SvoRayPasteSubscriptionFirst);
            return;
        }

        await ImportSimpleAsync(value);
    }

    private async void BtnImportFileSimple_Click(object sender, RoutedEventArgs e)
    {
        if (UI.OpenFileDialog(out var fileName, ResUI.SvoRayImportFileFilter) != true)
        {
            return;
        }

        string text;
        try
        {
            // A WireGuard config is a few hundred bytes; anything this large is not one.
            if (new FileInfo(fileName).Length > MaxConfigFileBytes)
            {
                ShowImportError(ResUI.SvoRayImportFailed);
                return;
            }
            text = await File.ReadAllTextAsync(fileName);
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay config file read failed: {ex.GetType().Name}");
            ShowImportError(ResUI.SvoRayImportError);
            return;
        }

        await ImportSimpleAsync(text.TrimEx());
    }

    /// <summary>
    /// The field is one line and would keep only "[Interface]" of a pasted config, so a pasted
    /// WireGuard config is imported whole, as if it came from a file.
    /// </summary>
    private async void TxtSubscriptionUrl_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text
            || !IsWireguardConfig(text))
        {
            return;
        }

        e.CancelCommand();
        await ImportSimpleAsync(text.TrimEx());
    }

    private static bool IsWireguardConfig(string text)
    {
        return text.Contains("[Interface]", StringComparison.OrdinalIgnoreCase)
               && text.Contains("[Peer]", StringComparison.OrdinalIgnoreCase);
    }

    private async Task ImportSimpleAsync(string value)
    {
        if (value.IsNullOrEmpty())
        {
            ShowImportError(ResUI.SvoRayImportFailed);
            return;
        }
        if (IsWireguardConfig(value)
            && WireguardFmt.ResolveConfig(value, out var unsupportedAmnezia) is null
            && unsupportedAmnezia)
        {
            ShowImportError(ResUI.SvoRayAwgUnsupported);
            return;
        }

        btnImportSubscriptionSimple.IsEnabled = false;
        btnImportFileSimple.IsEnabled = false;
        txtImportButton.Text = ResUI.SvoRayImporting;
        txtImportStatus.Visibility = Visibility.Collapsed;
        try
        {
            var replace = _importReplaces && ViewModel.StatusBarViewModel.HasProfiles;
            var success = await ViewModel.ImportSubscriptionAndRefreshAsync(value, replace);
            if (success)
            {
                _importFormPinned = false;
                _importReplaces = false;
                txtImportTitle.Text = ResUI.SvoRayAddConnection;
                UpdateSimpleImportState(true);
                await RefreshServerRoutingFlagAsync();
            }
            else
            {
                ShowImportError(ResUI.SvoRayImportFailed);
            }
        }
        catch (Exception ex)
        {
            // Log the failure kind only: the exception message can echo the private URL.
            Logging.SaveLog($"SvoRay import failed: {ex.GetType().Name}");
            ShowImportError(ResUI.SvoRayImportError);
        }
        finally
        {
            txtImportButton.Text = ResUI.SvoRayImport;
            btnImportSubscriptionSimple.IsEnabled = true;
            btnImportFileSimple.IsEnabled = true;
        }
    }

    /// <summary>Refreshes every subscription; the arrow turns while the downloads run.</summary>
    private async void BtnUpdateSubscriptions_Click(object sender, RoutedEventArgs e)
    {
        btnUpdateSubscriptions.IsEnabled = false;
        rotUpdateSubscriptions.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9))
        {
            RepeatBehavior = RepeatBehavior.Forever
        });
        try
        {
            // A failed download does not throw; the handler reports it through the result.
            // A successful update has rebuilt the routing already. The connection is restarted
            // only when the list or the rules really changed, so a refresh does not drop calls.
            var updated = await ViewModel.UpdateSubscriptionProcess(string.Empty, false);
            await ViewModel.RefreshSimpleUiAsync(keepCoreIfUnchanged: true);
            await RefreshServerRoutingFlagAsync();
            ShowSimpleStatus(updated ? ResUI.SvoRayServerListUpdated : ResUI.SvoRaySubscriptionDownloadFailed, !updated);
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay subscription update failed: {ex.GetType().Name}");
            ShowSimpleStatus(ResUI.SvoRaySubscriptionUpdateFailed, true);
        }
        finally
        {
            rotUpdateSubscriptions.BeginAnimation(RotateTransform.AngleProperty, null);
            btnUpdateSubscriptions.IsEnabled = true;
        }
    }

    /// <summary>
    /// The buttons inside the open server list: a subscription heading's bin removes the
    /// subscription with its servers, the cross of a server added on its own removes that
    /// server. The list closes first, so it does not cover the question.
    /// </summary>
    private async void SimpleServerItem_ButtonClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: "remove", DataContext: SimpleServerItem item })
        {
            return;
        }
        e.Handled = true;
        cmbSimpleServers.IsDropDownOpen = false;

        if (item.Kind == ESimpleServerItemKind.Subscription)
        {
            await RemoveSourceAsync(string.Format(ResUI.SvoRayRemoveSubscriptionConfirm, item.SourceLabel, item.Count), item.SubId, null);
        }
        else if (item is { IsServer: true, CanRemove: true })
        {
            await RemoveSourceAsync(string.Format(ResUI.SvoRayRemoveServerConfirm, item.SourceLabel), null, item.ID);
        }
    }

    /// <summary>
    /// A click on a heading does nothing and a click on the last row opens the import form:
    /// neither may become the selected server. Buttons inside a row get their own clicks.
    /// </summary>
    private void SimpleServerItem_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ComboBoxItem { DataContext: SimpleServerItem { IsServer: false } item } container
            || IsInsideButton(e.OriginalSource as DependencyObject, container))
        {
            return;
        }
        e.Handled = true;
        if (item.Kind == ESimpleServerItemKind.Add)
        {
            cmbSimpleServers.IsDropDownOpen = false;
            OpenImportForm(replace: false);
        }
    }

    private static bool IsInsideButton(DependencyObject? element, DependencyObject container)
    {
        for (var current = element; current is not null && current != container; current = VisualTreeHelper.GetParent(current))
        {
            if (current is ButtonBase)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Arrow keys on the closed selector step through every row, headings included. A row that
    /// is not a server passes the selection on to the nearest server in the same direction.
    /// </summary>
    private bool KeepSelectionOnServer(SelectionChangedEventArgs e)
    {
        if (cmbSimpleServers.SelectedItem is not SimpleServerItem { IsServer: false })
        {
            return false;
        }

        var items = cmbSimpleServers.Items;
        var index = cmbSimpleServers.SelectedIndex;
        var previous = e.RemovedItems.Count > 0 ? items.IndexOf(e.RemovedItems[0]) : -1;
        var step = previous > index ? -1 : 1;
        object? target = null;
        for (var i = index + step; i >= 0 && i < items.Count; i += step)
        {
            if (items[i] is SimpleServerItem { IsServer: true })
            {
                target = items[i];
                break;
            }
        }
        target ??= previous >= 0 ? items[previous] : null;
        // Not from inside SelectionChanged: the selector is still settling the current change.
        Dispatcher.BeginInvoke(() => cmbSimpleServers.SelectedItem = target);
        return true;
    }

    private async Task RemoveSourceAsync(string question, string? subId, string? indexId)
    {
        if (!SvoRayConfirmWindow.Ask(this, question, ResUI.SvoRayRemove))
        {
            return;
        }
        try
        {
            var wasConnected = _lastConnectionState is not ESvoRayConnectionState.Off;
            await ViewModel.RemoveSourceAsync(subId, indexId);
            if (wasConnected && !ViewModel.StatusBarViewModel.HasProfiles)
            {
                await ToggleConnectionAsync(false);
            }
            await RefreshServerRoutingFlagAsync();
            ShowSimpleStatus(ResUI.SvoRayRemoved, false);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay remove source", ex);
            ShowSimpleStatus(ResUI.SvoRayRemoveFailed, true);
        }
    }

    /// <summary>The import form's two tabs: a link (or a pasted config), or a .conf file.</summary>
    private void ShowImportKind(bool file)
    {
        ImportLinkPanel.Visibility = file ? Visibility.Collapsed : Visibility.Visible;
        btnImportFileSimple.Visibility = file ? Visibility.Visible : Visibility.Collapsed;
        txtImportStatus.Visibility = Visibility.Collapsed;
    }

    private async void BtnSupport_Click(object sender, RoutedEventArgs e)
    {
        string? supportUrl = null;
        try
        {
            var indexId = ViewModel?.StatusBarViewModel.SelectedServer?.ID;
            var profile = indexId.IsNullOrEmpty()
                ? null
                : await AppManager.Instance.GetProfileItem(indexId);
            var subId = profile?.Subid;
            var subscription = subId.IsNotEmpty()
                ? await AppManager.Instance.GetSubItem(subId)
                : null;
            supportUrl = subscription?.SupportUrl;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay support lookup", ex);
        }

        // A provider URL is opened only after this explicit click and only after validation.
        ProcUtils.ProcessStart(SvoRaySupportUrl.Resolve(supportUrl));
    }

    private async void TogSvoRayConnect_Click(object sender, RoutedEventArgs e)
    {
        await ToggleConnectionAsync(togSvoRayConnect.IsChecked == true);
    }

    /// <summary>
    /// Shared by the power button and the tray menu so both take the same path. What is actually
    /// switched depends on the mode: the TUN adapter, or the Windows system proxy.
    /// </summary>
    private async Task ToggleConnectionAsync(bool enable)
    {
        var statusBar = ViewModel.StatusBarViewModel;
        try
        {
            if (!enable)
            {
                // Both modes take the same path: the switches go down and the core is stopped.
                await statusBar.Disconnect();
                return;
            }

            var profile = await ConfigHandler.GetDefaultServer(_config);
            if (profile is null)
            {
                togSvoRayConnect.IsChecked = false;
                statusBar.SetConnectionState(
                    ESvoRayConnectionState.Error, ResUI.SvoRayAddAndSelectProfileFirst);
                return;
            }

            statusBar.SetConnectionState(ESvoRayConnectionState.Connecting);
            await SvoRayService.PrepareAsync(_config);

            // Simple mode has just made its own profile the active one; advanced mode shows
            // which routing profile is in use and would otherwise still name the previous one.
            await statusBar.RefreshRoutingsMenu();

            if (_config.SvoRayItem.Mode == ESvoRayMode.Tun)
            {
                // The tunnel switch owns the rest of this path: it asks for administrator rights
                // when they are missing, and its own reload is what starts the core.
                await statusBar.ClearSystemProxy();
                statusBar.EnableTun = true;
                return;
            }

            // The core is stopped while disconnected, so proxy mode always starts it here. Both
            // switches are written first and awaited: the reload reads them to decide whether the
            // core may run, and would take it straight back down if it still saw a cleared proxy.
            await statusBar.ConnectViaSystemProxy();
            await ViewModel.Reload();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay connect", ex);
            togSvoRayConnect.IsChecked = MainWindowViewModel.IsSvoRayConnectionRequested(_config);
            statusBar.SetConnectionState(
                ESvoRayConnectionState.Error, ResUI.SvoRayVpnSwitchFailed);
        }
    }

    /// <summary>
    /// Switches between proxy and TUN. An active connection is taken down through the mode it was
    /// established with before the new one is brought up: the two use different switches, and
    /// dropping the old one afterwards would leave the system proxy or the tunnel behind.
    /// </summary>
    private async Task ApplyModeAsync(ESvoRayMode mode)
    {
        if (_suppressModeEvents || _config.SvoRayItem.Mode == mode)
        {
            return;
        }

        var wasConnected = _lastConnectionState is ESvoRayConnectionState.On or ESvoRayConnectionState.Connecting;
        // The switch disconnects and reconnects; the kill switch stays up through the gap.
        _killSwitchHeld = wasConnected;
        try
        {
            if (wasConnected)
            {
                await ToggleConnectionAsync(false);
            }

            _config.SvoRayItem.Mode = mode;
            await ConfigHandler.SaveConfig(_config);
            UpdateGameModeView();

            if (wasConnected)
            {
                await ToggleConnectionAsync(true);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay mode", ex);
            ShowSimpleStatus(ResUI.SvoRayModeSwitchFailed, true);
        }
        finally
        {
            _killSwitchHeld = false;
            UpdateKillSwitch();
        }
    }

    private async void BtnSimpleRouting_Click(object sender, RoutedEventArgs e)
    {
        var window = new SimpleRoutingWindow(_config.SvoRayItem.RoutingMode, _config.SvoRayItem.RuleDomains,
            _config.SvoRayItem.UseServerRouting, _hasServerRouting, _config.SvoRayItem.CustomGameFolders)
        {
            Owner = this
        };
        if (window.ShowDialog() != true)
        {
            return;
        }

        try
        {
            _config.SvoRayItem.RoutingMode = window.ResultMode;
            _config.SvoRayItem.RuleDomains = window.ResultDomains;
            _config.SvoRayItem.UseServerRouting = window.ResultUseServerRouting;
            _config.SvoRayItem.CustomGameFolders = window.ResultGameFolders;
            await SvoRayRoutingHandler.ApplyAsync(_config);
            await ConfigHandler.SaveConfig(_config);
            await ViewModel.StatusBarViewModel.RefreshRoutingsMenu();
            UpdateRoutingSummary();

            // The core reads the routing profile at startup only, so a live connection has to be
            // rebuilt for the new list to mean anything.
            if (_lastConnectionState is not ESvoRayConnectionState.Off)
            {
                ShowSimpleStatus(ResUI.SvoRayApplyingRouting, false);
                await ViewModel.Reload();
            }
            else
            {
                ShowSimpleStatus(ResUI.SvoRayRoutingSaved, false);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay routing", ex);
            ShowSimpleStatus(ResUI.SvoRayRoutingSaveFailed, true);
        }
    }

    private void UpdateRoutingSummary()
    {
        var count = _config.SvoRayItem.RuleDomains.Count;
        var summary = _config.SvoRayItem.RoutingMode switch
        {
            ESvoRayRoutingMode.ProxyListed when count > 0 => string.Format(ResUI.SvoRayViaVpnCount, count, DomainsWord(count)),
            ESvoRayRoutingMode.ProxyListed => ResUI.SvoRayVpnNotUsed,
            _ when count > 0 => string.Format(ResUI.SvoRayWithoutVpnCount, count, DomainsWord(count)),
            _ => ResUI.SvoRayAllTrafficViaVpn
        };
        // Short on purpose: the summary shares one row with the label and is trimmed past it.
        var server = _config.SvoRayItem.UseServerRouting && _hasServerRouting;
        txtRoutingSummary.Text = (server, _config.SvoRayItem.RoutingMode) switch
        {
            (true, ESvoRayRoutingMode.BypassListed) when count > 0
                => string.Format(ResUI.SvoRayRoutingServerPlus, count, DomainsWord(count)),
            (true, ESvoRayRoutingMode.BypassListed) => ResUI.SvoRayRoutingFromServer,
            (true, _) => summary + ResUI.SvoRayServerRulesSuffix,
            _ => summary
        };
    }

    /// <summary>
    /// What the selected server's subscription last reported: whether it carries a routing
    /// profile, and the traffic used against its quota. Another subscription's rules or quota
    /// say nothing about this server, and a server added on its own has neither.
    /// </summary>
    private async Task RefreshServerRoutingFlagAsync()
    {
        try
        {
            // The selector itself, not the view model: SelectionChanged runs before the binding
            // has passed the new choice on, and the previous server's quota would stay on screen.
            // While the list is being rebuilt nothing is selected; the config already names the server.
            var indexId = SelectedServerId();
            var node = await AppManager.Instance.GetProfileItem(indexId);
            var sub = node?.Subid.IsNotEmpty() == true ? await AppManager.Instance.GetSubItem(node.Subid) : null;
            if (SelectedServerId() != indexId)
            {
                // Picked again meanwhile (the list refills after an import or a removal): that
                // choice has its own refresh, which must not be overwritten by this older one.
                return;
            }

            _hasServerRouting = SvoRayServerRouting.Parse(sub?.RoutingProfile) is not null;
            UpdateRoutingSummary();

            var usage = SvoRaySubscriptionUsage.Parse(sub?.UsageInfo);
            if (usage is null)
            {
                txtUsage.Visibility = Visibility.Collapsed;
                return;
            }

            var units = ResUI.SvoRayByteUnits;
            txtUsage.Text = usage.Total > 0
                ? string.Format(ResUI.SvoRayUsage, SvoRaySubscriptionUsage.FormatBytes(usage.Used, units),
                    SvoRaySubscriptionUsage.FormatBytes(usage.Total, units))
                : string.Format(ResUI.SvoRayUsageNoLimit, SvoRaySubscriptionUsage.FormatBytes(usage.Used, units));
            txtUsage.Foreground = usage.Total > 0 && usage.Used >= usage.Total * 0.9
                ? SvoRayPalette.Warning
                : SvoRayPalette.TextMuted;
            txtUsage.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay server routing flag", ex);
        }
    }

    private string SelectedServerId()
    {
        var id = (cmbSimpleServers.SelectedItem as ComboItem)?.ID;
        return id.IsNotEmpty() ? id! : _config.IndexId;
    }

    private static string DomainsWord(int count)
    {
        var tens = count % 100;
        var ones = count % 10;
        if (tens is >= 11 and <= 14)
        {
            return ResUI.SvoRayDomainMany;
        }
        return ones switch
        {
            1 => ResUI.SvoRayDomainOne,
            2 or 3 or 4 => ResUI.SvoRayDomainFew,
            _ => ResUI.SvoRayDomainMany
        };
    }

    /// <summary>
    /// Lays the hint card exactly under the mode switch and as wide as it, so it never leaves the
    /// window, whichever of the two marks it belongs to.
    /// </summary>
    private void FitModeHint(FrameworkElement mark)
    {
        if (mark.ToolTip is ToolTip tip && segMode.ActualWidth > 0)
        {
            tip.MaxWidth = segMode.ActualWidth;
            tip.Width = segMode.ActualWidth;
        }
    }

    /// <summary>
    /// TUN needs IPv4 forwarding off on the physical adapter, or its direct traffic is lost (see
    /// <see cref="SvoRayForwarding"/>). It is turned off while TUN is up, checked again every 20 s
    /// in case the software that turned it on does so again, and turned back on afterwards.
    /// </summary>
    private void UpdateForwardingGuard(ESvoRayConnectionState state)
    {
        var tunUp = state == ESvoRayConnectionState.On
            && _config.SvoRayItem.Mode == ESvoRayMode.Tun
            && _config.TunModeItem.EnableTun;
        if (tunUp)
        {
            if (_forwardingTimer is null)
            {
                _forwardingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
                _forwardingTimer.Tick += async (_, _) =>
                    await SvoRayForwarding.SuspendAsync(_config, _config.CoreBasicItem.BindInterface);
            }
            _forwardingTimer.Start();
            _ = SvoRayForwarding.SuspendAsync(_config, _config.CoreBasicItem.BindInterface);
        }
        else if (state is ESvoRayConnectionState.Off or ESvoRayConnectionState.Error)
        {
            _forwardingTimer?.Stop();
            _ = SvoRayForwarding.RestoreAsync(_config);
        }
    }

    #region Kill switch and autostart

    private void UpdateCoreWatch(ESvoRayConnectionState state)
    {
        if (state != ESvoRayConnectionState.On)
        {
            _coreWatchTimer?.Stop();
            return;
        }
        if (_coreWatchTimer is null)
        {
            _coreWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _coreWatchTimer.Tick += (_, _) => ViewModel?.CheckCoreAlive();
        }
        _coreWatchTimer.Start();
    }

    /// <summary>
    /// Puts the kill switch up while a connection is wanted - connecting, connected, or failed and
    /// not yet switched off - and takes it down once the user disconnects. Called on every state
    /// change; the timer then keeps it current, because the tunnel adapter appears only after the
    /// core has started and comes back under a new LUID when the core restarts.
    /// </summary>
    private void UpdateKillSwitch()
    {
        var wanted = _config.SvoRayItem.KillSwitch
            && (_killSwitchHeld || MainWindowViewModel.IsSvoRayConnectionRequested(_config));
        if (!wanted)
        {
            _killSwitchTimer?.Stop();
            SvoRayKillSwitch.Disengage();
            return;
        }

        var wasEngaged = SvoRayKillSwitch.IsEngaged;
        if (!SvoRayKillSwitch.Engage())
        {
            if (!wasEngaged)
            {
                ShowSimpleStatus(ResUI.SvoRayKillSwitchFailed, true);
            }
            return;
        }

        if (_killSwitchTimer is null)
        {
            _killSwitchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _killSwitchTimer.Tick += (_, _) => SvoRayKillSwitch.Engage();
        }
        _killSwitchTimer.Start();
    }

    private async void TogKillSwitch_Click(object sender, RoutedEventArgs e)
    {
        var enable = togKillSwitch.IsChecked == true;
        _config.SvoRayItem.KillSwitch = enable;
        try
        {
            await ConfigHandler.SaveConfig(_config);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay kill switch", ex);
        }

        var connected = MainWindowViewModel.IsSvoRayConnectionRequested(_config);
        UpdateKillSwitch();
        if (!enable || !connected || SvoRayKillSwitch.IsEngaged)
        {
            ShowSimpleStatus(enable ? ResUI.SvoRayKillSwitchOn : ResUI.SvoRayKillSwitchOff, false);
        }
        UpdateSimpleConnectionState(_lastConnectionState);

        // The core's config depends on the switch: with it on, the core resolves its server's
        // name itself rather than through Windows, which the switch cuts off. A running core
        // has to pick that up, or it loses its server once Windows' DNS cache runs out.
        if (connected && ViewModel is not null)
        {
            await ViewModel.Reload();
        }
    }

    /// <summary>
    /// Registers or removes the logon task. The switch shows what was actually done: if Windows
    /// refuses, it goes back to where it was.
    /// </summary>
    private async void TogAutoStart_Click(object sender, RoutedEventArgs e)
    {
        var enable = togAutoStart.IsChecked == true;
        togAutoStart.IsEnabled = false;
        try
        {
            _config.GuiItem.AutoRun = enable;
            if (!await Task.Run(() => AutoStartupHandler.UpdateTask(_config)))
            {
                throw new InvalidOperationException("the logon task was not registered");
            }
            await ConfigHandler.SaveConfig(_config);
            ShowSimpleStatus(enable ? ResUI.SvoRayAutoStartOn : ResUI.SvoRayAutoStartOff, false);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay autostart", ex);
            _config.GuiItem.AutoRun = !enable;
            ShowSimpleStatus(ResUI.SvoRayAutoStartFailed, true);
        }
        finally
        {
            togAutoStart.IsChecked = _config.GuiItem.AutoRun;
            togAutoStart.IsEnabled = true;
        }
    }

    /// <summary>
    /// Writes the logon task again at every start, so it points at this build and passes the
    /// autostart argument even if an earlier version registered it.
    /// </summary>
    private async Task RefreshAutoStartTaskAsync()
    {
        try
        {
            await Task.Run(() => AutoStartupHandler.UpdateTask(_config));
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay autostart", ex);
        }
    }

    /// <summary>
    /// Started by the logon task: stay in the tray and connect. Right after logon the network
    /// adapter is often still coming up and the profiles are still loading, so both are waited
    /// for - a minute at most - rather than connecting into an error.
    /// </summary>
    private async Task ConnectAtLogonAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline && !System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
        while (DateTime.UtcNow < deadline && ViewModel?.StatusBarViewModel.HasProfiles != true)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500));
        }

        // Nothing to connect to, or the last session's connection is already coming back.
        if (ViewModel?.StatusBarViewModel.HasProfiles != true
            || MainWindowViewModel.IsSvoRayConnectionRequested(_config))
        {
            return;
        }

        Logging.SaveLog("SvoRay autostart: connecting at logon");
        await ToggleConnectionAsync(true);
    }

    #endregion Kill switch and autostart

    #region SvoRay update

    private static Version CurrentVersion =>
        SvoRayAppUpdate.Normalize(typeof(MainWindow).Assembly.GetName().Version ?? new Version(0, 0, 0));

    /// <summary>
    /// A few seconds after start, so it never competes with connecting, and then every hour the
    /// app keeps running: whenever <see cref="SvoRayAppUpdate.CheckInterval"/> has passed since the
    /// last look, GitHub is asked again. A newer release is then offered by itself (see
    /// <see cref="OfferAppUpdate"/>). Failures stay in the log: an unreachable GitHub is no
    /// reason to bother anyone.
    /// </summary>
    private async Task CheckAppUpdateOnStartupAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(8));
        await CheckAppUpdateIfDueAsync();

        _appUpdateTimer ??= new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        _appUpdateTimer.Tick += async (_, _) => await CheckAppUpdateIfDueAsync();
        _appUpdateTimer.Start();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && _appUpdateOfferPending)
            {
                // Shown after the window has finished appearing, so the dialog has an owner on screen.
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, ShowPendingAppUpdateOffer);
            }
        };
        tbNotify.TrayBalloonTipClicked += (_, _) => ShowHideWindow(true);
    }

    private async Task CheckAppUpdateIfDueAsync()
    {
        var last = DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, _config.SvoRayItem.LastUpdateCheck));
        if (DateTimeOffset.UtcNow - last >= SvoRayAppUpdate.CheckInterval
            && await CheckAppUpdateAsync(manual: false))
        {
            OfferAppUpdate();
        }
    }

    /// <summary>
    /// Puts a newer release found by an automatic check in front of the user once: the install
    /// window when SvoRay is on screen, a Windows notification when it sits in the tray (a click
    /// opens SvoRay, and the window follows). "Later" keeps the footer button and holds the same
    /// question back for <see cref="SvoRayAppUpdate.OfferSnooze"/>.
    /// </summary>
    private void OfferAppUpdate()
    {
        if (_availableRelease is not { } release
            || !SvoRayAppUpdate.ShouldOffer(release.Version, _config.SvoRayItem.UpdateOfferedVersion,
                _config.SvoRayItem.UpdateOfferedAt, DateTimeOffset.UtcNow))
        {
            return;
        }

        _appUpdateOfferPending = true;
        if (IsVisible && WindowState != WindowState.Minimized)
        {
            ShowPendingAppUpdateOffer();
            return;
        }

        try
        {
            tbNotify.ShowNotification(
                string.Format(ResUI.SvoRayUpdateNotifyTitle, release.Version.ToString(3)),
                ResUI.SvoRayUpdateNotifyText);
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay update notification failed: {ex.GetType().Name}");
        }
    }

    private async void ShowPendingAppUpdateOffer()
    {
        if (!_appUpdateOfferPending || _appUpdateBusy || _availableRelease is not { } release
            || OwnedWindows.OfType<SvoRayUpdateWindow>().Any())
        {
            return;
        }

        _appUpdateOfferPending = false;
        _config.SvoRayItem.UpdateOfferedVersion = release.Version.ToString(3);
        _config.SvoRayItem.UpdateOfferedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        await ConfigHandler.SaveConfig(_config);

        var dialog = new SvoRayUpdateWindow(release, CurrentVersion) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            await InstallAppUpdateAsync(release);
        }
    }

    /// <summary>Asks GitHub for the latest release and updates the footer button.</summary>
    private async Task<bool> CheckAppUpdateAsync(bool manual)
    {
        if (_appUpdateBusy)
        {
            return false;
        }

        _appUpdateBusy = true;
        if (manual)
        {
            txtAppUpdate.Text = ResUI.SvoRayCheckingUpdates;
        }
        try
        {
            var check = await Task.Run(() => new SvoRayUpdateService().CheckAsync(CurrentVersion));
            if (check is null)
            {
                if (manual)
                {
                    ShowSimpleStatus(ResUI.SvoRayUpdateCheckFailed, true);
                }
                return false;
            }

            _availableRelease = check.Status == ESvoRayUpdateStatus.Available ? check.Release : null;
            _config.SvoRayItem.LastUpdateCheck = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _config.SvoRayItem.AvailableUpdateVersion = _availableRelease?.Version.ToString(3);
            await ConfigHandler.SaveConfig(_config);
            return true;
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay update check failed: {ex.GetType().Name}");
            return false;
        }
        finally
        {
            _appUpdateBusy = false;
            ShowAppUpdateState();
        }
    }

    /// <summary>
    /// The footer button: "Update to X.Y.Z" with a mint dot when a newer release is known,
    /// "Up to date" after a check that found none, "Check for updates" before any check.
    /// </summary>
    private void ShowAppUpdateState()
    {
        var known = _availableRelease?.Version
            ?? SvoRayAppUpdate.ParseVersion(_config.SvoRayItem.AvailableUpdateVersion);
        var newer = known is not null && known > CurrentVersion;

        dotAppUpdate.Visibility = newer ? Visibility.Visible : Visibility.Collapsed;
        icoAppUpdate.Visibility = newer ? Visibility.Collapsed : Visibility.Visible;
        txtAppUpdate.Foreground = newer ? SvoRayPalette.Accent : SvoRayPalette.TextSecondary;
        txtAppUpdate.Text = newer
            ? string.Format(ResUI.SvoRayUpdateTo, known!.ToString(3))
            : _config.SvoRayItem.LastUpdateCheck > 0 ? ResUI.SvoRayLatestVersion : ResUI.SvoRayCheckForUpdates;
        AutomationProperties.SetName(btnAppUpdate, txtAppUpdate.Text);
    }

    private async void BtnAppUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_appUpdateBusy)
        {
            return;
        }

        // A version remembered from an earlier start has no download links yet: look again.
        if (_availableRelease is null && !await CheckAppUpdateAsync(manual: true))
        {
            return;
        }
        if (_availableRelease is not { } release)
        {
            return;
        }

        var dialog = new SvoRayUpdateWindow(release, CurrentVersion) { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await InstallAppUpdateAsync(release);
    }

    /// <summary>
    /// Downloads and checks the installer, then hands over to it. The system proxy is cleared and
    /// the core stopped before the installer starts: the installer ends a running SvoRay by force,
    /// which would otherwise leave the proxy pointing at a core that is gone.
    /// </summary>
    private async Task InstallAppUpdateAsync(SvoRayRelease release)
    {
        _appUpdateBusy = true;
        btnAppUpdate.IsEnabled = false;
        var progress = new Progress<double>(value =>
            txtAppUpdate.Text = string.Format(ResUI.SvoRayDownloadingUpdate, (int)Math.Round(value * 100)));
        txtAppUpdate.Text = string.Format(ResUI.SvoRayDownloadingUpdate, 0);

        SvoRayVerifiedInstaller? installer = null;
        try
        {
            installer = await Task.Run(() => new SvoRayUpdateService().DownloadAsync(release, progress));

            await SysProxyHandler.UpdateSysProxy(_config, true);
            await CoreManager.Instance.CoreStop();
            await ConfigHandler.SaveConfig(_config);

            Process.Start(new ProcessStartInfo
            {
                FileName = installer.Path,
                Arguments = SvoRayAppUpdate.InstallerArguments,
                UseShellExecute = false,
            });
            installer.Dispose();
            installer = null;

            tbNotify.Dispose();
            await AppManager.Instance.AppExitAsync(true);
        }
        catch (SvoRayUpdateException ex)
        {
            Logging.SaveLog($"SvoRay update: {ex.Failure}");
            ShowSimpleStatus(ex.Failure == ESvoRayUpdateFailure.HashMismatch
                ? ResUI.SvoRayUpdateHashMismatch
                : ResUI.SvoRayUpdateDownloadFailed, true);
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay update install failed: {ex.GetType().Name}");
            ShowSimpleStatus(ResUI.SvoRayUpdateLaunchFailed, true);
            // The core was stopped for the installer that did not start: bring the connection back.
            await ViewModel.Reload();
        }
        finally
        {
            installer?.Dispose();
            _appUpdateBusy = false;
            btnAppUpdate.IsEnabled = true;
            ShowAppUpdateState();
        }
    }

    #endregion SvoRay update

    /// <summary>
    /// Keeps the tray icon, its tooltip and its menu in step with the connection state.
    /// </summary>
    private async void ApplyTrayState(ESvoRayConnectionState state)
    {
        _trayState = state;

        menuTrayState.Header = WindowsManager.GetNotifyToolTip(state);
        menuTrayToggle.Header = state is ESvoRayConnectionState.On or ESvoRayConnectionState.Connecting
            ? ResUI.SvoRayDisable
            : ResUI.SvoRayEnable;
        menuTrayToggle.IsEnabled = state != ESvoRayConnectionState.Connecting;

        tbNotify.ToolTipText = WindowsManager.GetNotifyToolTip(state);
        tbNotify.Icon = await WindowsManager.Instance.GetNotifyIcon(state, _config.SvoRayItem.GameMode);
        Icon = WindowsManager.Instance.GetAppIcon(_config);
    }

    private void MenuTrayToggle_Click(object sender, RoutedEventArgs e)
    {
        var enable = _trayState is not (ESvoRayConnectionState.On or ESvoRayConnectionState.Connecting);
        ViewModel?.StatusBarViewModel.ConnectToggleRequested.Publish(enable);
    }

    private async void MenuTrayExit_Click(object sender, RoutedEventArgs e)
    {
        tbNotify.Dispose();
        await AppManager.Instance.AppExitAsync(true);
    }

    /// <summary>
    /// Measures the delay of the selected profile through the proxy itself: a temporary core
    /// is started and a request goes out through it. A plain TCP probe was rejected on
    /// purpose - a server can complete a TCP handshake while the proxy on it does not work,
    /// and reporting that as success would mislead.
    /// </summary>
    private async void BtnCheckPing_Click(object sender, RoutedEventArgs e)
    {
        if (_lastConnectionState == ESvoRayConnectionState.On)
        {
            await CheckLiveConnectionAsync();
            return;
        }

        var indexId = ViewModel?.StatusBarViewModel.SelectedServer?.ID;
        if (indexId.IsNullOrEmpty())
        {
            ShowSimpleStatus(ResUI.SvoRaySelectProfileFirst, true);
            return;
        }

        var profile = await AppManager.Instance.GetProfileItem(indexId);
        if (profile is null)
        {
            ShowSimpleStatus(ResUI.SvoRayProfileNotFound, true);
            return;
        }

        BeginPingCheck(indexId);

        // RunLoop is fire-and-forget and reports through the callback on a worker thread.
        // Results arrive as {IndexId, Delay}; a final {"", <message>} marks the end of the run.
        var service = new SpeedtestService(_config, result =>
        {
            Application.Current?.Dispatcher.InvokeAsync(() => OnPingResult(result));
            return Task.CompletedTask;
        });
        _ = Task.Run(() => service.RunLoop(ESpeedActionType.Realping, [profile]));
    }

    /// <summary>
    /// Answers the question the user would otherwise open an IP-check site for: is traffic really
    /// going through the tunnel right now. The request is made through the local proxy port of the
    /// running core, so it tests the live connection rather than starting a second one - and it
    /// holds in proxy mode too, where a browser that ignores the system proxy would say nothing.
    /// </summary>
    private async Task CheckLiveConnectionAsync()
    {
        _pingTimeoutTimer?.Stop();
        _pingIndexId = null;
        btnCheckPing.IsEnabled = false;
        icoCheckPing.Kind = PackIconKind.TimerSandEmpty;
        icoCheckPing.Foreground = SvoRayPalette.TextSecondary;
        txtCheckPing.Text = ResUI.SvoRayChecking;
        txtCheckPing.Foreground = SvoRayPalette.TextSecondary;

        try
        {
            var port = AppManager.Instance.GetLocalPort(EInboundProtocol.socks);
            var proxy = new WebProxy($"socks5://{Global.Loopback}:{port}");

            var delay = await ConnectionHandler.GetRealPingTime(proxy);
            if (delay <= 0)
            {
                ShowPingFailure(ResUI.SvoRayNoResponse);
                ShowSimpleStatus(ResUI.SvoRayTrafficCheckFailed, true);
                return;
            }

            // Only the country is shown. The exit address is the server address, which simple
            // mode keeps off screen on purpose; advanced mode reports it in full.
            var info = await ConnectionHandler.GetIPInfo(proxy);
            var country = info?.Country;

            icoCheckPing.Kind = PackIconKind.ShieldCheck;
            var delayText = string.Format(ResUI.SvoRayMilliseconds, delay);
            txtCheckPing.Text = delayText;
            txtCheckPing.Foreground = SvoRayPalette.Accent;
            icoCheckPing.Foreground = SvoRayPalette.Accent;
            ShowSimpleStatus(country.IsNullOrEmpty() || country == "unknown"
                ? string.Format(ResUI.SvoRayVpnWorks, delayText)
                : string.Format(ResUI.SvoRayVpnWorksCountry, country, delayText), false);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay live check", ex);
            ShowPingFailure(ResUI.SvoRayError);
        }
        finally
        {
            btnCheckPing.IsEnabled = true;
        }
    }

    private void BeginPingCheck(string indexId)
    {
        _pingIndexId = indexId;
        btnCheckPing.IsEnabled = false;
        icoCheckPing.Kind = PackIconKind.TimerSandEmpty;
        txtCheckPing.Text = ResUI.SvoRayChecking;
        txtCheckPing.Foreground = SvoRayPalette.TextSecondary;

        // The run can end without ever reporting a delay - the core may fail to start at all.
        // Without this the button would stay disabled for the rest of the session.
        _pingTimeoutTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _pingTimeoutTimer.Tick -= OnPingTimeout;
        _pingTimeoutTimer.Tick += OnPingTimeout;
        _pingTimeoutTimer.Stop();
        _pingTimeoutTimer.Start();
    }

    private void OnPingResult(SpeedTestResult result)
    {
        // Delay for our profile is the only interesting message. The service also reports IP
        // info and a completion notice, and both arrive with no delay value.
        if (_pingIndexId is null || result.IndexId != _pingIndexId || result.Delay.IsNullOrEmpty())
        {
            return;
        }

        // The service reuses Delay for progress as well as for the answer: it sends the
        // "Testing..." placeholder before the run starts and the number once the measurement
        // is done. Only a number is an answer. Treating the placeholder as one made the button
        // report a failure instantly, before anything had been measured, and then discard the
        // real result because the request was already considered finished.
        if (!int.TryParse(result.Delay, out var delay))
        {
            return;
        }

        _pingTimeoutTimer?.Stop();
        _pingIndexId = null;
        btnCheckPing.IsEnabled = true;

        if (delay <= 0)
        {
            // The underlying message can carry the server address, so it stays out of simple mode.
            ShowPingFailure(ResUI.SvoRayNoResponse);
            return;
        }

        icoCheckPing.Kind = PackIconKind.SpeedometerMedium;
        txtCheckPing.Text = string.Format(ResUI.SvoRayMilliseconds, delay);
        var brush = SvoRayPalette.ForDelay(delay);
        txtCheckPing.Foreground = brush;
        icoCheckPing.Foreground = brush;
    }

    private void OnPingTimeout(object? sender, EventArgs e)
    {
        _pingTimeoutTimer?.Stop();
        _pingIndexId = null;
        btnCheckPing.IsEnabled = true;
        ShowPingFailure(ResUI.SvoRayNoResponse);
    }

    private void ShowPingFailure(string text)
    {
        icoCheckPing.Kind = PackIconKind.CloseCircleOutline;
        icoCheckPing.Foreground = SvoRayPalette.Danger;
        txtCheckPing.Text = text;
        txtCheckPing.Foreground = SvoRayPalette.Danger;
        ShowSimpleStatus(ResUI.SvoRayProfileNoResponse, true);
    }

    /// <summary>
    /// A delay belongs to one profile only. Keeping it on screen after the user picks another
    /// one would show a number that was never measured for what is now selected.
    /// </summary>
    private void ResetPingResult()
    {
        _pingTimeoutTimer?.Stop();
        _pingIndexId = null;
        btnCheckPing.IsEnabled = _lastConnectionState
            is ESvoRayConnectionState.Off or ESvoRayConnectionState.On;
        icoCheckPing.Kind = PackIconKind.SpeedometerMedium;
        icoCheckPing.Foreground = SvoRayPalette.TextSecondary;
        txtCheckPing.Text = ResUI.SvoRayCheck;
        txtCheckPing.Foreground = SvoRayPalette.TextSecondary;
    }

    private void UpdateSimpleConnectionState(ESvoRayConnectionState state)
    {
        _lastConnectionState = state;
        UpdateForwardingGuard(state);
        UpdateKillSwitch();
        UpdateCoreWatch(state);
        togSvoRayConnect.IsChecked = state is ESvoRayConnectionState.Connecting or ESvoRayConnectionState.On;
        togSvoRayConnect.IsEnabled = state != ESvoRayConnectionState.Connecting;
        // The template tells "connecting" and "error" apart from plain on/off through Tag.
        togSvoRayConnect.Tag = state.ToString();
        txtConnectionTitle.Foreground = state switch
        {
            ESvoRayConnectionState.On => SvoRayPalette.Accent,
            ESvoRayConnectionState.Connecting => SvoRayPalette.Warning,
            ESvoRayConnectionState.Error => SvoRayPalette.Danger,
            _ => SvoRayPalette.Text
        };

        // Switching modes mid-handshake would take down a connection that is not up yet.
        rdoModeProxy.IsEnabled = rdoModeTun.IsEnabled = state != ESvoRayConnectionState.Connecting;

        // The button asks two different questions. Disconnected it measures the selected profile,
        // which starts a second core - not something to do while TUN holds the default route.
        // Connected it probes the tunnel that is already up, which is the more useful of the two:
        // it says whether traffic really leaves through the server right now.
        btnCheckPing.IsEnabled = state is ESvoRayConnectionState.Off or ESvoRayConnectionState.On
            && _pingIndexId is null;
        btnCheckPing.ToolTip = state switch
        {
            ESvoRayConnectionState.On => ResUI.SvoRayCheckLiveTip,
            ESvoRayConnectionState.Off => ResUI.SvoRayCheckProfileTip,
            _ => ResUI.SvoRayCheckUnavailableTip
        };

        switch (state)
        {
            case ESvoRayConnectionState.Connecting:
                txtConnectionTitle.Text = ResUI.SvoRayConnecting;
                txtConnectionSubtitle.Text = SvoRayKillSwitch.IsEngaged
                    ? ResUI.SvoRayKillSwitchBlockingSuffix.TrimStart(' ', '·')
                    : string.Empty;
                break;

            case ESvoRayConnectionState.On:
                txtConnectionTitle.Text = ResUI.SvoRayVpnOn;
                txtConnectionSubtitle.Text = (_config.SvoRayItem.Mode == ESvoRayMode.Proxy
                    ? ResUI.SvoRayProxyOnDescription
                    : ResUI.SvoRayTunOnDescription)
                    + (SvoRayRoutingHandler.GamesBypassVpn(_config.SvoRayItem) ? ResUI.SvoRayGamesBypassSuffix : string.Empty);
                break;

            case ESvoRayConnectionState.Error:
                txtConnectionTitle.Text = ResUI.SvoRayConnectionError;
                txtConnectionSubtitle.Text = (ViewModel?.StatusBarViewModel.ConnectionErrorText
                    ?? ResUI.SvoRayConnectionStartFailed)
                    + (SvoRayKillSwitch.IsEngaged ? ResUI.SvoRayKillSwitchBlockingSuffix : string.Empty);
                break;

            default:
                txtConnectionTitle.Text = ResUI.SvoRayVpnOff;
                txtConnectionSubtitle.Text = ResUI.SvoRaySelectProfileAndConnect;
                break;
        }
    }

    private void OnProgramStarted(object state, bool timeout)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            ShowHideWindow(true);
        });
    }

    private async Task DelegateSnackMsg(string content)
    {
        MainSnackbar.MessageQueue?.Enqueue(content);
        await Task.CompletedTask;
    }

    private void OnHotkeyHandler(EGlobalHotkey e)
    {
        switch (e)
        {
            case EGlobalHotkey.ShowForm:
                ShowHideWindow(null);
                break;

            case EGlobalHotkey.SystemProxyClear:
            case EGlobalHotkey.SystemProxySet:
            case EGlobalHotkey.SystemProxyUnchanged:
            case EGlobalHotkey.SystemProxyPac:
                AppEvents.SysProxyChangeRequested.Publish((ESysProxyType)((int)e - 1));
                break;
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        e.Cancel = true;
        ShowHideWindow(false);
    }

    private async void Current_SessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        Logging.SaveLog("Current_SessionEnding");
        StorageUI();
        await AppManager.Instance.AppExitAsync(false);
    }

    private void Shutdown(bool obj)
    {
        Application.Current.Shutdown();
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl))
        {
            switch (e.Key)
            {
                case Key.V:
                    if (Keyboard.FocusedElement is TextBox)
                    {
                        return;
                    }
                    AddServerViaClipboardAsync().ContinueWith(_ => { });

                    break;

                case Key.S:
                    ScanScreenTaskAsync().ContinueWith(_ => { });
                    break;
            }
        }
        else
        {
            if (e.Key == Key.F5)
            {
                ViewModel?.Reload();
            }
        }
    }

    private void MenuClose_Click(object sender, RoutedEventArgs e)
    {
        StorageUI();
        ShowHideWindow(false);
    }

    private void MenuPromotion_Click(object sender, RoutedEventArgs e)
    {
        ProcUtils.ProcessStart($"{Utils.Base64Decode(Global.PromotionUrl)}?t={DateTime.Now.Ticks}");
    }

    private void MenuSettingsSetUWP_Click(object sender, RoutedEventArgs e)
    {
        ProcUtils.ProcessStart(Utils.GetBinPath("EnableLoopback.exe"));
    }

    public async Task AddServerViaClipboardAsync()
    {
        var clipboardData = WindowsUtils.GetClipboardData();
        if (clipboardData.IsNotEmpty() && ViewModel != null)
        {
            await ViewModel.AddServerViaClipboardAsync(clipboardData);
        }
    }

    private async Task ScanScreenTaskAsync()
    {
        ShowHideWindow(false);

        if (Application.Current?.MainWindow is Window window)
        {
            var bytes = QRCodeWindowsUtils.CaptureScreen(window);
            await ViewModel?.ScanScreenResult(bytes);
        }

        ShowHideWindow(true);
    }

    private void MenuCheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        _checkUpdateView ??= new CheckUpdateView();
        _checkUpdateView.ViewModel = ViewModel?.CheckUpdateViewModel;
        DialogHost.Show(_checkUpdateView, "RootDialog");

        AppEvents.HasUpdateNotified.Publish(false);
    }

    private void MenuBackupAndRestore_Click(object sender, RoutedEventArgs e)
    {
        _backupAndRestoreView ??= new BackupAndRestoreView();
        _backupAndRestoreView.ViewModel = ViewModel?.BackupAndRestoreViewModel;
        DialogHost.Show(_backupAndRestoreView, "RootDialog");
    }

    #endregion Event

    #region UI

    public void ShowHideWindow(bool? blShow)
    {
        var bl = blShow ?? !AppManager.Instance.ShowInTaskbar;
        if (bl)
        {
            this?.Show();
            if (this?.WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            this?.Activate();
            this?.Focus();
        }
        else
        {
            this?.Hide();
        }
        AppManager.Instance.ShowInTaskbar = bl;
    }

    protected override void OnLoaded(object? sender, RoutedEventArgs e)
    {
        // The base restores one remembered size for the window as a whole, which is the wrong
        // shape for whichever mode it did not come from. Keep it only when it still fits the
        // mode that is about to be shown, then let that mode decide; a size below the mode's
        // minimum (an old save of a minimised window) gives way to the default there.
        base.OnLoaded(sender, e);
        var restored = new Size(Width, Height);
        if (SimplePanel.Visibility == Visibility.Visible)
        {
            if (restored.Width <= SimpleMaxWidth)
            {
                _simpleSize = restored;
            }
        }
        else
        {
            _advancedSize = restored;
        }
        ApplyWindowSize(SimplePanel.Visibility == Visibility.Visible);

        if (_config.UiItem.AutoHideStartup || App.StartedAtLogon)
        {
            ShowHideWindow(false);
        }
        RestoreUI();
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, PrebuildAdvancedPanel);
    }

    /// <summary>
    /// Builds the advanced screen once, while the app is idle after start: its first showing
    /// used to apply every template (server table, tabs, toolbar) at the moment of the switch and
    /// stall the fade. Hidden takes part in layout without being drawn or clickable; the panel is
    /// collapsed again right after, so nothing on screen changes.
    /// </summary>
    private void PrebuildAdvancedPanel()
    {
        if (AdvancedPanel.Visibility != Visibility.Collapsed || _modeSwitching)
        {
            return;
        }
        AdvancedPanel.Visibility = Visibility.Hidden;
        AdvancedPanel.UpdateLayout();
        AdvancedPanel.Visibility = Visibility.Collapsed;
    }

    private void RestoreUI()
    {
        if (_config.UiItem.MainGirdHeight1 > 0 && _config.UiItem.MainGirdHeight2 > 0)
        {
            if (_config.UiItem.MainGirdOrientation == EGirdOrientation.Horizontal)
            {
                gridMain.ColumnDefinitions[0].Width = new GridLength(_config.UiItem.MainGirdHeight1, GridUnitType.Star);
                gridMain.ColumnDefinitions[2].Width = new GridLength(_config.UiItem.MainGirdHeight2, GridUnitType.Star);
            }
            else if (_config.UiItem.MainGirdOrientation == EGirdOrientation.Vertical)
            {
                gridMain1.RowDefinitions[0].Height = new GridLength(_config.UiItem.MainGirdHeight1, GridUnitType.Star);
                gridMain1.RowDefinitions[2].Height = new GridLength(_config.UiItem.MainGirdHeight2, GridUnitType.Star);
            }
        }
    }

    private void StorageUI()
    {
        if (NormalSize() is { } size)
        {
            ConfigHandler.SaveWindowSizeItem(_config, GetType().Name, size.Width, size.Height);
        }

        if (_config.UiItem.MainGirdOrientation == EGirdOrientation.Horizontal)
        {
            ConfigHandler.SaveMainGirdHeight(_config, gridMain.ColumnDefinitions[0].ActualWidth, gridMain.ColumnDefinitions[2].ActualWidth);
        }
        else if (_config.UiItem.MainGirdOrientation == EGirdOrientation.Vertical)
        {
            ConfigHandler.SaveMainGirdHeight(_config, gridMain1.RowDefinitions[0].ActualHeight, gridMain1.RowDefinitions[2].ActualHeight);
        }
    }

    private void UpdateLayout(EGirdOrientation orientation)
    {
        var currentLayoutDisposables = new MultipleDisposable();
        _layoutBindingsDisposable.Create(currentLayoutDisposables);

        gridMain.Visibility = orientation == EGirdOrientation.Horizontal ? Visibility.Visible : Visibility.Collapsed;
        gridMain1.Visibility = orientation == EGirdOrientation.Vertical ? Visibility.Visible : Visibility.Collapsed;
        gridMain2.Visibility = orientation == EGirdOrientation.Tab ? Visibility.Visible : Visibility.Collapsed;

        switch (orientation)
        {
            case EGirdOrientation.Horizontal:
                this.WhenAnyValue(v => v.ViewModel.ProfilesViewModel)
                    .Subscribe(vm => ViewHost.Show(tabProfiles, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.MsgViewModel)
                    .Subscribe(vm => ViewHost.Show(tabMsgView, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.ClashProxiesViewModel)
                    .Subscribe(vm => ViewHost.Show(tabClashProxies, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.ClashConnectionsViewModel)
                    .Subscribe(vm => ViewHost.Show(tabClashConnections, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.OneWayBind(ViewModel, vm => vm.ShowClashUI, v => v.tabMsgView.Visibility).DisposeWith(currentLayoutDisposables);
                this.OneWayBind(ViewModel, vm => vm.ShowClashUI, v => v.tabClashProxies.Visibility).DisposeWith(currentLayoutDisposables);
                this.OneWayBind(ViewModel, vm => vm.ShowClashUI, v => v.tabClashConnections.Visibility).DisposeWith(currentLayoutDisposables);
                this.Bind(ViewModel, vm => vm.TabMainSelectedIndex, v => v.tabMain.SelectedIndex).DisposeWith(currentLayoutDisposables);
                break;

            case EGirdOrientation.Vertical:
                this.WhenAnyValue(v => v.ViewModel.ProfilesViewModel)
                    .Subscribe(vm => ViewHost.Show(tabProfiles1, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.MsgViewModel)
                    .Subscribe(vm => ViewHost.Show(tabMsgView1, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.ClashProxiesViewModel)
                    .Subscribe(vm => ViewHost.Show(tabClashProxies1, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.ClashConnectionsViewModel)
                    .Subscribe(vm => ViewHost.Show(tabClashConnections1, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.OneWayBind(ViewModel, vm => vm.ShowClashUI, v => v.tabMsgView1.Visibility).DisposeWith(currentLayoutDisposables);
                this.OneWayBind(ViewModel, vm => vm.ShowClashUI, v => v.tabClashProxies1.Visibility).DisposeWith(currentLayoutDisposables);
                this.OneWayBind(ViewModel, vm => vm.ShowClashUI, v => v.tabClashConnections1.Visibility).DisposeWith(currentLayoutDisposables);
                this.Bind(ViewModel, vm => vm.TabMainSelectedIndex, v => v.tabMain1.SelectedIndex).DisposeWith(currentLayoutDisposables);
                break;

            case EGirdOrientation.Tab:
            default:
                this.WhenAnyValue(v => v.ViewModel.ProfilesViewModel)
                    .Subscribe(vm => ViewHost.Show(tabProfiles2, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.MsgViewModel)
                    .Subscribe(vm => ViewHost.Show(tabMsgView2, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.ClashProxiesViewModel)
                    .Subscribe(vm => ViewHost.Show(tabClashProxies2, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.WhenAnyValue(v => v.ViewModel.ClashConnectionsViewModel)
                    .Subscribe(vm => ViewHost.Show(tabClashConnections2, vm))
                    .DisposeWith(currentLayoutDisposables);
                this.OneWayBind(ViewModel, vm => vm.ShowClashUI, v => v.tabClashProxies2.Visibility).DisposeWith(currentLayoutDisposables);
                this.OneWayBind(ViewModel, vm => vm.ShowClashUI, v => v.tabClashConnections2.Visibility).DisposeWith(currentLayoutDisposables);
                this.Bind(ViewModel, vm => vm.TabMainSelectedIndex, v => v.tabMain2.SelectedIndex).DisposeWith(currentLayoutDisposables);
                break;
        }

        RestoreUI();
    }

    private void AddHelpMenuItem()
    {
        var coreInfo = CoreInfoManager.Instance.GetCoreInfo();
        foreach (var it in coreInfo
            .Where(t => t.CoreType is not ECoreType.v2fly
                        and not ECoreType.hysteria))
        {
            var item = new MenuItem()
            {
                Tag = it.Url.Replace(@"/releases", ""),
                Header = string.Format(ResUI.menuWebsiteItem, it.CoreType.ToString().Replace("_", " ")).UpperFirstChar()
            };
            item.Click += MenuItem_Click;
            menuHelp.Items.Add(item);
        }
    }

    private void MenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item)
        {
            ProcUtils.ProcessStart(item.Tag.ToString());
        }
    }

    #endregion UI
}
