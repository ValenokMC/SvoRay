using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using v2rayN.Manager;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The App section (plan 2.7): appearance, startup, updates, backup and, for experts, hotkeys,
/// tests, data and cores. What v2rayN's settings window, theme view, hotkey window, backup view,
/// update checker and template window held for the app itself lives here now.
/// </summary>
/// <remarks>
/// Config fields go through <see cref="SvoRayPage.BindSettings"/>: shown fresh on every visit,
/// saved by the save bar, only the changed ones written. The core of each protocol and the
/// hotkeys are the page's own state (a list each), saved by the same bar. What acted at once
/// before still does: autostart and the language run the home screen's code (through
/// <see cref="ISvoRayAppActions"/>), theme, accent and font size v2rayN's ThemeSettingViewModel,
/// the core checker its own view model, the "for experts" switch <see cref="SvoRayExpertMode"/>.
/// </remarks>
public partial class AppSettingsPage
{
    private static readonly string[] Keys =
    [
        SettingKey(nameof(Config.UiItem), nameof(UIItem.AutoHideStartup)),
        SettingKey(nameof(Config.GuiItem), nameof(GUIItem.AutoUpdateInterval)),
        SettingKey(nameof(Config.SvoRayItem), nameof(SvoRayItem.AutoInstallUpdates)),
        SettingKey(nameof(Config.UiItem), nameof(UIItem.CurrentFontFamily)),
        SettingKey(nameof(Config.GuiItem), nameof(GUIItem.EnableHWA)),
        SettingKey(nameof(Config.ConstItem), nameof(ConstItem.GeoSourceUrl)),
        SettingKey(nameof(Config.ConstItem), nameof(ConstItem.SrsSourceUrl)),
        SettingKey(nameof(Config.ConstItem), nameof(ConstItem.RouteRulesTemplateSourceUrl)),
        SettingKey(nameof(Config.GuiItem), nameof(GUIItem.RootCertProvider)),
        SettingKey(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedPingTestUrl)),
        SettingKey(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedTestUrl)),
        SettingKey(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.UdpTestTarget)),
        SettingKey(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.IPAPIUrl)),
        SettingKey(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedTestTimeout)),
        SettingKey(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.MixedConcurrencyCount)),
        SettingKey(nameof(Config.GuiItem), nameof(GUIItem.EnableStatistics)),
        SettingKey(nameof(Config.GuiItem), nameof(GUIItem.DisplayRealTimeSpeed)),
        SettingKey(nameof(Config.GuiItem), nameof(GUIItem.TrayMenuServersLimit)),
        SettingKey(nameof(Config.UiItem), nameof(UIItem.DoubleClick2Activate)),
        SettingKey(nameof(Config.UiItem), nameof(UIItem.EnableDragDropSort)),
        SettingKey(nameof(Config.GuiItem), nameof(GUIItem.KeepOlderDedupl)),
    ];

    private static readonly string WebDavPassword = SettingKey(nameof(Config.WebDavItem), nameof(WebDavItem.Password));

    private static readonly string[] WebDavKeys =
    [
        SettingKey(nameof(Config.WebDavItem), nameof(WebDavItem.Url)),
        SettingKey(nameof(Config.WebDavItem), nameof(WebDavItem.UserName)),
        WebDavPassword,
        SettingKey(nameof(Config.WebDavItem), nameof(WebDavItem.DirName)),
    ];

    private readonly SvoRayCoreTypeEdit _coreTypes = new();
    private readonly Dictionary<EConfigType, ComboBox> _coreFields = [];
    private readonly Dictionary<EGlobalHotkey, TextBox> _hotkeyFields = [];
    private List<KeyEventItem> _hotkeys = [];
    private List<KeyEventItem> _savedHotkeys = [];
    private bool _wired;
    private bool _loading;

    public AppSettingsPage()
    {
        InitializeComponent();
        Settings = BindSettings(Keys);
        WebDav = BindSettings(WebDavKeys);
        DataContext = this;

        fldGeoSource.Options = Global.GeoFilesSources;
        fldSrsSource.Options = Global.SingboxRulesetSources;
        fldRulesSource.Options = Global.RoutingRulesSources;
        fldDelayUrl.Options = Global.SpeedPingTestUrls;
        fldSpeedUrl.Options = Global.SpeedTestUrls;
        fldUdpTarget.Options = Global.UdpTestTargets;
        fldIpUrl.Options = Global.IPAPIUrls;
        fldGeoSource.Hint = fldSrsSource.Hint = fldRulesSource.Hint = "https://";
        cmbRootCert.ItemsSource = Global.RootCertProviders;
        _ = LoadFontsAsync();

        BuildCoreRows();
        BuildHotkeyRows();
        _coreTypes.Changed += (_, _) => RefreshOwnChanges();

        togExpert.Click += async (_, _) => await SvoRayExpertMode.Current.SetAsync(togExpert.IsChecked == true);
        togAutoStart.Click += TogAutoStart_Click;
        rdoLanguageRu.Checked += async (_, _) => await ApplyLanguageAsync("ru");
        rdoLanguageEn.Checked += async (_, _) => await ApplyLanguageAsync("en");
        btnSubscriptionUpdates.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Subscriptions);
        btnUwpLoopback.Click += (_, _) => SvoRayCoreGuard.StartProgram(Utils.GetCoreBinPath("EnableLoopback.exe"));
        btnClearHotkeys.Click += (_, _) =>
        {
            _hotkeys.Clear();
            ShowHotkeys();
            RefreshOwnChanges();
        };
        btnTemplateXray.Click += (_, _) => OpenTemplate(ECoreType.Xray);
        btnTemplateSingbox.Click += (_, _) => OpenTemplate(ECoreType.sing_box);
        btnLocalBackup.Click += BtnLocalBackup_Click;
        btnLocalRestore.Click += BtnLocalRestore_Click;
        btnWebDavCheck.Click += async (_, _) => await RunWebDavAsync(vm => vm.WebDavCheckCmd);
        btnWebDavBackup.Click += async (_, _) => await RunWebDavAsync(vm => vm.RemoteBackupCmd);
        btnWebDavRestore.Click += async (_, _) =>
        {
            if (Window.GetWindow(this) is { } owner
                && SvoRayConfirmWindow.Ask(owner, ResUI.SvoRayAppRestoreConfirm, ResUI.SvoRayAppRestoreConfirmButton))
            {
                await RunWebDavAsync(vm => vm.RemoteRestoreCmd);
            }
        };
        pwdWebDav.PasswordChanged += (_, _) =>
        {
            if (!_loading && !Equals(WebDav[WebDavPassword] as string ?? string.Empty, pwdWebDav.Password))
            {
                WebDav[WebDavPassword] = pwdWebDav.Password;
            }
        };
        WebDav.PropertyChanged += (_, _) => ShowWebDavPassword();
        btnRebootAsAdmin.Tag = Utils.IsAdministrator() ? ResUI.SvoRayAdministrator : ResUI.SvoRayStandardMode;
    }

    /// <summary>The page's config fields, for XAML: Settings[GuiItem.EnableHWA].</summary>
    public SvoRaySettingsBinder Settings { get; }

    /// <summary>The WebDAV fields, kept apart so its actions can save them first (as v2rayN's check did).</summary>
    public SvoRaySettingsBinder WebDav { get; }

    private ISvoRayAppActions? Actions => Shell as ISvoRayAppActions;

    private static string SettingKey(string item, string property) => SvoRaySettingsCatalog.KeyOf(item, property);

    protected internal override void OnShown()
    {
        if (!_wired && Actions is { } actions)
        {
            _wired = true;
            WireWindow(actions);
        }

        var config = AppManager.Instance.Config;
        _loading = true;
        try
        {
            togExpert.IsChecked = SvoRayExpertMode.Current.IsOn;
            togAutoStart.IsChecked = config.GuiItem.AutoRun;
            rdoLanguageRu.IsChecked = config.UiItem.CurrentLanguage.Equals("ru", StringComparison.OrdinalIgnoreCase);
            rdoLanguageEn.IsChecked = rdoLanguageRu.IsChecked != true;

            _coreTypes.Load(config);
            ShowCoreTypes();
            _savedHotkeys = SvoRayHotkeys.Merge(config.GlobalHotkeys ?? []);
            if (!HotkeysChanged)
            {
                _hotkeys = SvoRayHotkeys.Merge(_savedHotkeys);
            }
            ShowHotkeys();
            EnsureListed(cmbFont, Settings[SettingKey(nameof(Config.UiItem), nameof(UIItem.CurrentFontFamily))] as string);
        }
        finally
        {
            _loading = false;
        }
        ShowWebDavPassword();
        RefreshOwnChanges();
        _ = ShowTemplateStatesAsync();
    }

    protected internal override void OnHidden()
    {
        HotkeyManager.Instance.IsPause = false;
    }

    #region Save bar

    /// <summary>
    /// Checks the numbers (the binder only converts types), then saves the page's own state and
    /// its config fields with one write of the config and at most one reload. When the file
    /// cannot be written, everything goes back as it was and the bar stays.
    /// </summary>
    protected internal override async Task<bool> SaveChangesAsync()
    {
        var invalid = Keys.FirstOrDefault(key => !SvoRayAppSettingsRules.IsValid(key, Settings[key]));
        if (invalid is not null)
        {
            Shell?.ShowStatus(string.Format(ResUI.SvoRayAppInvalidValue, Global.SpeedTestConcurrencyCountMin, SvoRayAppSettingsRules.MinSpeedTestTimeout), true);
            return false;
        }

        var config = AppManager.Instance.Config;
        // Read before the save writes them: which fields this save changes.
        var live = new SvoRaySettingsEdit(Keys);
        live.Load(config);
        var changed = Keys.Where(key => !SameValue(live.GetValue(key), Settings[key])).ToList();
        var needsRestart = SvoRayAppSettingsRules.NeedsRestart(changed);
        var baseReloads = changed.Any(key => SvoRaySettingsCatalog.Get(key).ReloadsCore);
        // The base writes exactly what its binders hold as changed.
        var baseWrites = Settings.HasChanges || WebDav.HasChanges;

        // The page's own state goes into the config first; the base's save then writes it too.
        var previousCores = config.CoreTypeItem?.Select(item => new CoreTypeItem { ConfigType = item.ConfigType, CoreType = item.CoreType }).ToList();
        var previousHotkeys = config.GlobalHotkeys;
        var hotkeysChanged = HotkeysChanged;
        var cores = _coreTypes.ApplyTo(config);
        if (hotkeysChanged)
        {
            config.GlobalHotkeys = SvoRayHotkeys.Merge(_hotkeys);
        }
        var ownChanges = hotkeysChanged || cores.Count > 0;

        try
        {
            if (ownChanges && !baseWrites && await ConfigHandler.SaveConfig(config) != 0)
            {
                throw new IOException("The config file could not be written.");
            }
            if (!await base.SaveChangesAsync())
            {
                throw new IOException("The page's settings were not saved.");
            }
        }
        catch
        {
            config.CoreTypeItem = previousCores ?? [];
            config.GlobalHotkeys = previousHotkeys;
            throw;
        }

        _coreTypes.Commit(cores);
        if (hotkeysChanged)
        {
            _savedHotkeys = SvoRayHotkeys.Merge(config.GlobalHotkeys);
            Actions?.ReloadHotkeys();
        }
        RefreshOwnChanges();

        // The core of a protocol is read when the config is built, as after v2rayN's window;
        // the base has already reloaded when one of its fields asked for it.
        if (cores.Count > 0 && !baseReloads && Shell is { } shell)
        {
            await shell.SettingsSavedAsync(reloadsCore: true);
        }
        if (needsRestart)
        {
            bdRestartNotice.Visibility = Visibility.Visible;
        }
        return true;
    }

    /// <summary>As the settings edit compares: an empty text is the same as none.</summary>
    private static bool SameValue(object? a, object? b)
        => (a is null or "" && b is null or "") || Equals(a, b);

    protected internal override async Task DiscardChangesAsync()
    {
        _coreTypes.Discard();
        _hotkeys = SvoRayHotkeys.Merge(_savedHotkeys);
        _loading = true;
        try
        {
            ShowCoreTypes();
            ShowHotkeys();
        }
        finally
        {
            _loading = false;
        }
        await base.DiscardChangesAsync();
        ShowWebDavPassword();
        RefreshOwnChanges();
    }

    private bool HotkeysChanged => !SvoRayHotkeys.SameBindings(_hotkeys, _savedHotkeys);

    private void RefreshOwnChanges() => SetHasChanges(_coreTypes.HasChanges || HotkeysChanged);

    #endregion Save bar

    #region The window's parts

    /// <summary>Hooks up what comes from the window, once it is there (before the first showing).</summary>
    private void WireWindow(ISvoRayAppActions actions)
    {
        if (actions.ThemeSettings is { } theme)
        {
            // The theme's default ("" in the config) follows Windows, as FollowSystem does: one
            // choice, "As in Windows", stands for both (SvoRayThemeValue.Shown) and writes "".
            // The other lists start with "Default": v2rayN's empty value or 0, which would
            // otherwise read as an empty field.
            var themes = new List<ThemeChoice>
            {
                new(string.Empty, ResUI.SvoRayAppThemeSystem),
                new(nameof(ETheme.Dark), ResUI.SvoRayAppThemeDark),
                new(nameof(ETheme.Light), ResUI.SvoRayAppThemeLight),
            };
            // A theme stored by another build (Avalonia's "Aquatic") is shown by its name rather
            // than as an empty field.
            var shown = SvoRayThemeValue.Shown(theme.CurrentTheme);
            if (themes.All(t => t.Value != shown))
            {
                themes.Add(new ThemeChoice(shown, shown));
            }
            cmbTheme.ItemsSource = themes;
            // Nothing goes back as null, so only picking "As in Windows" writes ""
            // (SvoRayThemeValue.ToSave), and a stored FollowSystem is left as it is until then.
            cmbTheme.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty,
                new Binding(nameof(theme.CurrentTheme))
                {
                    Source = theme,
                    Mode = BindingMode.TwoWay,
                    Converter = SvoRayThemeChoiceConverter.Instance
                });
            WireAccent(theme);
            // Only the sizes SvoRay's window lays out well (SvoRayFontScale); a size set in
            // v2rayN's window beyond them is listed by its number, like an unknown theme.
            var sizes = new[] { new FontSizeChoice(0, ResUI.SvoRayValueDefault) }
                .Concat(SvoRayFontScale.Sizes
                    .Select(size => new FontSizeChoice(size, size.ToString(CultureInfo.CurrentCulture))))
                .ToList();
            void ListStoredSize()
            {
                if (theme.CurrentFontSize >= Global.MinFontSize && sizes.All(s => s.Value != theme.CurrentFontSize))
                {
                    sizes.Add(new FontSizeChoice(theme.CurrentFontSize, theme.CurrentFontSize.ToString(CultureInfo.CurrentCulture)));
                    cmbFontSize.Items.Refresh();
                    // The binding gave the size before it was in the list: select it now.
                    cmbFontSize.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedValueProperty)?.UpdateTarget();
                }
            }
            ListStoredSize();
            cmbFontSize.ItemsSource = sizes;
            theme.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(theme.CurrentFontSize))
                {
                    Dispatcher.BeginInvoke(ListStoredSize);
                }
            };
            cmbFontSize.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty,
                new Binding(nameof(theme.CurrentFontSize)) { Source = theme, Mode = BindingMode.TwoWay });
        }

        var update = actions.AppUpdate;
        btnAppUpdate.SetBinding(TagProperty, new Binding(nameof(update.Text)) { Source = update });
        update.PropertyChanged += (_, _) => ShowAppUpdate(update);
        ShowAppUpdate(update);
        btnAppUpdate.Click += async (_, _) => await actions.RunAppUpdateAsync();

        if (actions.MainViewModel is not { } main)
        {
            return;
        }

        btnRebootAsAdmin.Command = main.RebootAsAdminCmd;
        btnOpenDataFolder.Command = main.OpenTheFileLocationCmd;
        btnClearStatistics.Click += async (_, _) =>
        {
            // The notice comes once the statistics are gone and the server list is refreshed.
            if (await RunAsync(main.ClearServerStatisticsCmd))
            {
                Shell?.ShowStatus(ResUI.SvoRayAppStatisticsCleared, false);
            }
        };

        // v2rayN's checker, geo files only: no core and not v2rayN's own update (SvoRayUpdateChecks).
        var checker = main.CheckUpdateViewModel;
        lstCoreUpdates.ItemsSource = new ListCollectionView(checker.CheckUpdateModels)
        {
            Filter = item => item is CheckUpdateModel model && SvoRayUpdateChecks.IsShown(model)
        };
        togUpdateViaProxy.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
            new Binding(nameof(checker.EnableUpdateViaProxy)) { Source = checker, Mode = BindingMode.TwoWay });
        btnCheckOnly.Click += (_, _) =>
        {
            SvoRayUpdateChecks.UntickHidden(checker.CheckUpdateModels);
            Run(checker.CheckOnlyCmd);
        };
        btnCheckAndUpdate.Click += (_, _) =>
        {
            SvoRayUpdateChecks.UntickHidden(checker.CheckUpdateModels);
            Run(checker.CheckUpdateCmd);
        };
        // The checker reports a failure of its own on v2rayN's row, which this page does not show
        // (and SvoRay's list does not even have): the window's notice says it instead.
        checker.CheckOnlyCmd.ThrownExceptions.Subscribe(ShowCheckerFailure);
        checker.CheckUpdateCmd.ThrownExceptions.Subscribe(ShowCheckerFailure);

        // Backup and restore report through their message, as v2rayN's view showed it.
        main.BackupAndRestoreViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BackupAndRestoreViewModel.OperationMsg)
                && main.BackupAndRestoreViewModel.OperationMsg is { Length: > 0 } message)
            {
                Dispatcher.BeginInvoke(() => Shell?.ShowStatus(message, message != ResUI.OperationSuccess));
            }
        };
    }

    private void ShowAppUpdate(SvoRayAppUpdateState update)
    {
        dotAppUpdate.Visibility = update.IsNewer ? Visibility.Visible : Visibility.Collapsed;
        btnAppUpdate.IsEnabled = !update.IsBusy;
        AutomationProperties.SetName(btnAppUpdate, $"{ResUI.SvoRayAppSvoRayUpdate}: {update.Text}");
    }

    private static void Run(ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    /// <summary>
    /// Runs a command of the window's view model and waits for it. False when it could not run
    /// (it is already running) or failed; the command logs its own failures.
    /// </summary>
    private static Task<bool> RunAsync(ReactiveCommand<RxVoid, RxVoid> command)
    {
        if (!((ICommand)command).CanExecute(null))
        {
            return Task.FromResult(false);
        }
        var done = new TaskCompletionSource<bool>();
        command.Execute().Subscribe(new CompletionObserver(done));
        return done.Task;
    }

    private void ShowCheckerFailure(Exception ex)
    {
        Dispatcher.BeginInvoke(() => Shell?.ShowStatus(SvoRayUpdateChecks.FailureText(ex), true));
    }

    /// <summary>Turns the end of a command's run into a task: true when it completed, false when it failed.</summary>
    private sealed class CompletionObserver(TaskCompletionSource<bool> done) : IObserver<RxVoid>
    {
        public void OnNext(RxVoid value)
        {
        }

        public void OnError(Exception error) => done.TrySetResult(false);

        public void OnCompleted() => done.TrySetResult(true);
    }

    private async void TogAutoStart_Click(object sender, RoutedEventArgs e)
    {
        if (Actions is not { } actions)
        {
            return;
        }
        togAutoStart.IsEnabled = false;
        try
        {
            togAutoStart.IsChecked = await actions.SetAutoStartAsync(togAutoStart.IsChecked == true);
        }
        finally
        {
            togAutoStart.IsEnabled = true;
        }
    }

    private async Task ApplyLanguageAsync(string language)
    {
        if (_loading || Actions is not { } actions)
        {
            return;
        }
        if (await actions.SetLanguageAsync(language))
        {
            txtLanguageNotice.Text = ResUI.SvoRayLanguageRestartNotice;
            txtLanguageNotice.Foreground = SvoRayPalette.Warning;
            return;
        }

        var current = AppManager.Instance.Config.UiItem.CurrentLanguage;
        _loading = true;
        rdoLanguageRu.IsChecked = current.Equals("ru", StringComparison.OrdinalIgnoreCase);
        rdoLanguageEn.IsChecked = rdoLanguageRu.IsChecked != true;
        _loading = false;
        txtLanguageNotice.Text = ResUI.SvoRayLanguageSaveFailed;
        txtLanguageNotice.Foreground = SvoRayPalette.Danger;
    }

    #endregion The window's parts

    #region Backup

    private async void BtnLocalBackup_Click(object sender, RoutedEventArgs e)
    {
        if (Backup is not { } backup || UI.SaveFileDialog(out var fileName, "Zip|*.zip") != true)
        {
            return;
        }
        await backup.LocalBackup(fileName);
    }

    private async void BtnLocalRestore_Click(object sender, RoutedEventArgs e)
    {
        if (Backup is not { } backup
            || UI.OpenFileDialog(out var fileName, "Zip|*.zip|All|*.*") != true
            || Window.GetWindow(this) is not { } owner
            || !SvoRayConfirmWindow.Ask(owner, ResUI.SvoRayAppRestoreConfirm, ResUI.SvoRayAppRestoreConfirmButton))
        {
            return;
        }
        await backup.LocalRestore(fileName);
    }

    private BackupAndRestoreViewModel? Backup => Actions?.MainViewModel?.BackupAndRestoreViewModel;

    /// <summary>
    /// A WebDAV action on what the fields show: the changed WebDAV fields are saved first (v2rayN's
    /// check saved them too), then the view model takes them and runs.
    /// </summary>
    private async Task RunWebDavAsync(Func<BackupAndRestoreViewModel, ICommand> command)
    {
        if (Backup is not { } backup)
        {
            return;
        }
        var written = WebDav.Apply();
        try
        {
            if (written.WrittenKeys.Count > 0 && await ConfigHandler.SaveConfig(AppManager.Instance.Config) != 0)
            {
                throw new IOException("The config file could not be written.");
            }
        }
        catch (Exception ex)
        {
            written.Undo();
            Logging.SaveLog("SvoRay WebDAV settings", ex);
            Shell?.ShowStatus(ResUI.SvoRayChangesSaveFailed, true);
            return;
        }
        written.Commit();
        backup.SelectedSource = JsonUtils.DeepCopy(AppManager.Instance.Config.WebDavItem) ?? new WebDavItem();
        Run(command(backup));
    }

    private void ShowWebDavPassword()
    {
        var password = WebDav[WebDavPassword] as string ?? string.Empty;
        if (pwdWebDav.Password != password)
        {
            _loading = true;
            pwdWebDav.Password = password;
            _loading = false;
        }
    }

    #endregion Backup

    #region Cores

    private void BuildCoreRows()
    {
        foreach (var (type, label) in SvoRayCoreTypeEdit.Protocols)
        {
            var combo = new ComboBox
            {
                MinWidth = 120,
                ItemsSource = SvoRayCoreTypeEdit.Cores,
                Style = (Style)FindResource("App.Combo")
            };
            AutomationProperties.SetName(combo, label);
            combo.SelectionChanged += (_, _) =>
            {
                if (!_loading && combo.SelectedItem is string core)
                {
                    _coreTypes.Set(type, core);
                }
            };
            _coreFields[type] = combo;
            pnlCoreTypes.Children.Add(new HeaderedContentControl
            {
                Header = label,
                Content = combo,
                Style = (Style)FindResource("SvoRay.SettingValue")
            });
        }
    }

    private void ShowCoreTypes()
    {
        foreach (var (type, combo) in _coreFields)
        {
            combo.SelectedItem = _coreTypes.Get(type);
        }
    }

    /// <summary>Whether each template is on, beside its row: an enabled one replaces SvoRay's own config.</summary>
    private async Task ShowTemplateStatesAsync()
    {
        try
        {
            var xray = await AppManager.Instance.GetFullConfigTemplateItem(ECoreType.Xray);
            var singbox = await AppManager.Instance.GetFullConfigTemplateItem(ECoreType.sing_box);
            btnTemplateXray.Tag = xray?.Enabled == true ? ResUI.SvoRayAppTemplateOn : ResUI.SvoRayAppTemplateOff;
            btnTemplateSingbox.Tag = singbox?.Enabled == true ? ResUI.SvoRayAppTemplateOn : ResUI.SvoRayAppTemplateOff;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay config templates", ex);
        }
    }

    /// <summary>A full config template in the editor panel, saved by its own button as in v2rayN's window.</summary>
    private void OpenTemplate(ECoreType core)
    {
        if (Shell is not { } shell)
        {
            return;
        }
        var editor = new SvoRayTemplateEditor(core);
        editor.Saved += async (_, _) =>
        {
            shell.CloseEditor();
            shell.ShowStatus(ResUI.SvoRayAppTemplateSaved, false);
            await ShowTemplateStatesAsync();
            await shell.SettingsSavedAsync(reloadsCore: true);
        };
        shell.ShowEditor(core == ECoreType.Xray ? ResUI.SvoRayAppTemplateXray : ResUI.SvoRayAppTemplateSingbox, editor);
    }

    #endregion Cores

    #region Hotkeys

    private void BuildHotkeyRows()
    {
        foreach (var action in SvoRayHotkeys.Actions)
        {
            var label = action switch
            {
                EGlobalHotkey.ShowForm => ResUI.SvoRayAppHotkeyShowWindow,
                SvoRayHotkeys.ToggleVpn => ResUI.SvoRayAppHotkeyToggleVpn,
                _ => ResUI.SvoRayAppHotkeySwitchMode
            };
            var field = new TextBox
            {
                Width = 190,
                IsReadOnlyCaretVisible = false,
                Style = (Style)FindResource("SvoRay.SettingTextField")
            };
            AutomationProperties.SetName(field, label);
            // While a field listens, a hotkey already bound reaches the field instead of firing.
            field.GotKeyboardFocus += (_, _) => HotkeyManager.Instance.IsPause = true;
            field.LostKeyboardFocus += (_, _) => HotkeyManager.Instance.IsPause = false;
            field.PreviewKeyDown += (_, e) => HotkeyField_PreviewKeyDown(action, field, e);
            _hotkeyFields[action] = field;
            pnlHotkeys.Children.Add(new HeaderedContentControl
            {
                Header = label,
                Content = field,
                Style = (Style)FindResource("SvoRay.SettingValue")
            });
        }
    }

    /// <summary>
    /// What v2rayN's hotkey window did with a key press, with two changes: Tab still moves on,
    /// and Backspace or Delete alone clears the field.
    /// </summary>
    private void HotkeyField_PreviewKeyDown(EGlobalHotkey action, TextBox field, KeyEventArgs e)
    {
        if (e.Key == Key.Tab || e.Key == Key.Escape)
        {
            return;
        }
        e.Handled = true;
        var modifiers = Keyboard.Modifiers;
        _hotkeys.RemoveAll(item => item.EGlobalHotkey == action);

        if (!((e.Key is Key.Back or Key.Delete) && modifiers == ModifierKeys.None))
        {
            Key[] modifierKeys = [Key.LeftCtrl, Key.RightCtrl, Key.LeftShift, Key.RightShift, Key.LeftAlt, Key.RightAlt, Key.LWin, Key.RWin];
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            _hotkeys.Add(new KeyEventItem
            {
                EGlobalHotkey = action,
                KeyCode = (int)(modifierKeys.Contains(key) ? Key.None : key),
                Alt = (modifiers & ModifierKeys.Alt) == ModifierKeys.Alt,
                Control = (modifiers & ModifierKeys.Control) == ModifierKeys.Control,
                Shift = (modifiers & ModifierKeys.Shift) == ModifierKeys.Shift
            });
        }
        field.Text = Describe(_hotkeys.FirstOrDefault(item => item.EGlobalHotkey == action));
        RefreshOwnChanges();
    }

    private void ShowHotkeys()
    {
        foreach (var (action, field) in _hotkeyFields)
        {
            field.Text = Describe(_hotkeys.FirstOrDefault(item => item.EGlobalHotkey == action));
        }
    }

    /// <summary>"Control + Shift + F" as v2rayN's window wrote it.</summary>
    private static string Describe(KeyEventItem? item)
    {
        if (item is null)
        {
            return string.Empty;
        }
        var text = new StringBuilder();
        if (item.Control)
        {
            text.Append($"{ModifierKeys.Control} + ");
        }
        if (item.Shift)
        {
            text.Append($"{ModifierKeys.Shift} + ");
        }
        if (item.Alt)
        {
            text.Append($"{ModifierKeys.Alt} + ");
        }
        if (item.KeyCode is int code && (Key)code != Key.None)
        {
            text.Append((Key)code);
        }
        return text.ToString();
    }

    #endregion Hotkeys

    #region Fonts

    /// <summary>v2rayN's font list: the families of the TTF/TTC files in the guiFonts folder, and "default".</summary>
    private async Task LoadFontsAsync()
    {
        var fonts = await Task.Run(() =>
        {
            var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            try
            {
                // Checked paths only (SvoRayPaths.FontFiles): the folder is in the data folder.
                foreach (var file in SvoRayPaths.FontFiles(Utils.GetFontsPath(), Utils.StartupPath()))
                {
                    foreach (var family in Fonts.GetFontFamilies(file))
                    {
                        foreach (var typeface in family.GetTypefaces())
                        {
                            if (!typeface.TryGetGlyphTypeface(out var glyph))
                            {
                                continue;
                            }
                            var name = glyph.Win32FamilyNames.TryGetValue(new CultureInfo("en-us"), out var en) ? en : null;
                            if (name.IsNotEmpty())
                            {
                                names.Add(name!);
                                break;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logging.SaveLog("SvoRay fonts", ex);
            }
            return names.ToList();
        });

        _loading = true;
        try
        {
            cmbFont.ItemsSource = new List<string> { string.Empty }.Concat(fonts).ToList();
            EnsureListed(cmbFont, Settings[SettingKey(nameof(Config.UiItem), nameof(UIItem.CurrentFontFamily))] as string);
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>
    /// Puts the stored value into a selector's list when it is not there (a font removed from the
    /// folder), so the selector shows it rather than an empty choice that would read as an edit.
    /// </summary>
    private static void EnsureListed(ComboBox combo, string? value)
    {
        if (combo.ItemsSource is List<string> items && !items.Contains(value ?? string.Empty))
        {
            combo.ItemsSource = items.Append(value ?? string.Empty).ToList();
        }
    }

    #endregion Fonts

    #region Accent

    /// <summary>
    /// The accent selector: "Default" (no colour stored, SvoRay's own accent) and then v2rayN's
    /// swatches. The view model holds a swatch or nothing, so the two are kept in step by hand.
    /// </summary>
    private void WireAccent(v2rayN.ViewModels.ThemeSettingViewModel theme)
    {
        // "Default" shows SvoRay's own accent as the theme in use draws it (a deeper mint in light).
        var choices = new[] { new AccentChoice(null, ResUI.SvoRayValueDefault, SvoRayAdaptivePalette.Current.DefaultAccent) }
            .Concat(theme.Swatches
                .Where(swatch => swatch.ExemplarHue is not null)
                .Select(swatch => new AccentChoice(swatch, SvoRayAccentName.Label(swatch.Name), swatch.ExemplarHue!.Color)))
            .ToList();
        cmbAccent.ItemsSource = choices;

        var syncing = false;
        void ShowSwatch()
        {
            syncing = true;
            try
            {
                cmbAccent.SelectedItem = choices.FirstOrDefault(c => c.Swatch is not null && c.Swatch.Name == theme.SelectedSwatch?.Name)
                    ?? choices[0];
            }
            finally
            {
                syncing = false;
            }
        }

        cmbAccent.SelectionChanged += async (_, _) =>
        {
            if (syncing || cmbAccent.SelectedItem is not AccentChoice choice)
            {
                return;
            }
            if (choice.Swatch is { } swatch)
            {
                theme.SelectedSwatch = swatch;
            }
            else
            {
                await theme.UseDefaultAccentAsync();
            }
        };
        theme.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(v2rayN.ViewModels.ThemeSettingViewModel.SelectedSwatch))
            {
                Dispatcher.BeginInvoke(ShowSwatch);
            }
        };
        SvoRayAdaptivePalette.Current.Changed += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            var shade = SvoRayAdaptivePalette.Current.DefaultAccent;
            if (choices[0].Color != shade)
            {
                choices[0] = choices[0] with { Color = shade };
                cmbAccent.Items.Refresh();
                ShowSwatch();
            }
        });
        ShowSwatch();
    }

    #endregion Accent

    // The choices read as their label: SvoRay.ComboBox's closed box shows the item itself and
    // does not go through DisplayMemberPath, which only the open list uses.

    /// <summary>A theme in the selector: the stored name ("" for v2rayN's default) and what the user reads.</summary>
    public sealed record ThemeChoice(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>A font size in the selector: the stored size (0 for v2rayN's default) and what the user reads.</summary>
    public sealed record FontSizeChoice(int Value, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>An accent in the selector: v2rayN's swatch (none for SvoRay's own accent), its name and colour.</summary>
    public sealed record AccentChoice(MaterialDesignColors.Swatch? Swatch, string Label, Color Color)
    {
        public override string ToString() => Label;
    }
}
