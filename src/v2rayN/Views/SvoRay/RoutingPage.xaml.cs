using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The Routing section (see the page contract in SvoRayPage.cs).
/// The basic part is what the simple screen's routing window used to be: the subscription's
/// rules, how the domain list applies, the domains and the game folders. It edits a draft
/// (SvoRayRoutingDraft) behind the shell's save bar; saving writes it into SvoRayItem and runs
/// the same path the window did (ISvoRayRoutingHost.ApplyRoutingAsync).
/// The part for experts is v2rayN's rule sets, on v2rayN's own view models: the list and the
/// domain strategies (RoutingSettingViewModel), a set in the side panel (RoutingSetEditor on
/// RoutingRuleSettingViewModel) and a rule in the side panel (RoutingRuleEditor on
/// RoutingRuleDetailsViewModel). Those actions are stored at once, as in v2rayN's window.
/// </summary>
public partial class RoutingPage
{
    private readonly Config _config = AppManager.Instance.Config;
    private readonly SvoRayRoutingDraft _draft = new();
    private RoutingSettingViewModel? _sets;
    private IDisposable? _setsInteraction;
    private bool _syncing;
    private bool _isShown;

    /// <summary>A set (and rule) left open in the panel when another section was shown.</summary>
    private SetSession? _parked;

    /// <summary>The answer the rule-set view model's own yes/no question gets: the page asked already.</summary>
    private bool _confirmed;

    /// <summary>Counts the scans for games, so only the latest one fills the list.</summary>
    private int _gamesScan;

    /// <summary>The user's own folders as the list shows them, as last checked on disk.</summary>
    private List<SvoRayFolderLine>? _gameFolderLines;

    public RoutingPage()
    {
        // v2rayN's domain strategies are config fields: they go through the binder and the save
        // bar (page contract, point 5), not through RoutingSettingViewModel's own auto-save.
        Settings = BindSettings(DomainStrategyKey, DomainStrategy4SingboxKey);
        InitializeComponent();
        DataContext = this;
        SvoRayPanelDialogs.EnsureInstalled();

        lstDomains.ItemsSource = _draft.Domains;
        _draft.Changed += (_, _) =>
        {
            ShowDraft();
            UpdateHasChanges();
        };
        ShowDraft();

        togServerRouting.Click += (_, _) => _draft.UseServerRouting = togServerRouting.IsChecked == true;
        togBypassTorrents.Click += (_, _) => _draft.BypassTorrents = togBypassTorrents.IsChecked == true;
        rdoBypassListed.Checked += (_, _) => SetMode(ESvoRayRoutingMode.BypassListed);
        rdoProxyListed.Checked += (_, _) => SetMode(ESvoRayRoutingMode.ProxyListed);
        rdoListOff.Checked += (_, _) => SetMode(ESvoRayRoutingMode.ListOff);

        btnAddDomain.Click += (_, _) => AddDomain();
        btnClearDomains.Click += (_, _) => ClearDomains();
        btnRussiaPreset.Click += async (_, _) => await AddRussiaPresetAsync();
        // Text in the field is added on Save, so it is an unsaved change like the list's.
        txtDomain.TextChanged += (_, _) => UpdateHasChanges();
        txtDomain.PreviewKeyDown += (_, e) =>
        {
            // Shift+Enter is the way to break a line; a bare Enter keeps meaning "add this".
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                AddDomain();
            }
        };
        btnAddGameFolder.Click += (_, _) => AddGameFolder();
        btnRescanGames.Click += (_, _) => ScanGames();

        RoutingUi.ForwardWheel(lstDomains, PageScroll);
        RoutingUi.ForwardWheel(lstRoutingSets, PageScroll);

        cmbDomainStrategy.ItemsSource = Global.DomainStrategies;
        cmbDomainStrategy4Singbox.ItemsSource = Global.DomainStrategies4Sbox;
        expExpert.Expanded += (_, _) => LoadSets();
        lstRoutingSets.PreviewMouseLeftButtonUp += LstRoutingSets_PreviewMouseLeftButtonUp;
        lstRoutingSets.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && lstRoutingSets.SelectedItem is RoutingSetRow row)
            {
                e.Handled = true;
                await OpenSetAsync(row);
            }
        };
        btnAddSet.Click += (_, _) => OpenSetEditor(new RoutingItem(), readOnly: false);
        btnImportBuiltinSets.Click += async (_, _) => await ImportBuiltinSetsAsync();
    }

    private static readonly string DomainStrategyKey =
        SvoRaySettingsCatalog.KeyOf(nameof(Config.RoutingBasicItem), nameof(RoutingBasicItem.DomainStrategy));

    private static readonly string DomainStrategy4SingboxKey =
        SvoRaySettingsCatalog.KeyOf(nameof(Config.RoutingBasicItem), nameof(RoutingBasicItem.DomainStrategy4Singbox));

    /// <summary>The config fields of the page (the domain strategies), for the XAML to bind to.</summary>
    public SvoRaySettingsBinder Settings { get; }

    private ISvoRayRoutingHost? Host => Shell as ISvoRayRoutingHost;

    protected internal override void OnShown()
    {
        _isShown = true;
        if (!HasChanges)
        {
            // The home screen or a subscription refresh may have changed the config meanwhile.
            _draft.Load(_config.SvoRayItem);
        }
        // Left editable even before a profile arrives: the choice still applies to the one the
        // next subscription update may bring.
        togServerRouting.Opacity = Host?.HasServerRouting == true ? 1 : 0.6;
        if (expExpert.IsExpanded)
        {
            LoadSets();
        }
        ReopenParked();
        // A folder may have gone, or come back with its drive, while another section was shown.
        ShowGameFolders(recheck: true);
        ScanGames();
    }

    protected internal override void OnHidden()
    {
        _isShown = false;
    }

    protected internal override async Task<bool> SaveChangesAsync()
    {
        // Text still sitting in the field was typed to be added, not to be discarded.
        if (txtDomain.Text.TrimEx().IsNotEmpty() && !AddDomain())
        {
            return false;
        }
        if (Host is not { } host)
        {
            return false;
        }

        // One reload at most: when the strategies changed too, the base save after the rebuild
        // reloads (SettingsSavedAsync) with both in place.
        if (_draft.HasChanges)
        {
            var settings = _config.SvoRayItem;
            var before = (settings.RoutingMode, settings.UseServerRouting, settings.BypassTorrents, settings.RuleDomains, settings.CustomGameFolders);
            _draft.ApplyTo(settings);
            try
            {
                await host.ApplyRoutingAsync(reloadCore: !Settings.HasChanges);
            }
            catch
            {
                // Not saved: the config keeps what it had, the page keeps the edits and the bar.
                (settings.RoutingMode, settings.UseServerRouting, settings.BypassTorrents, settings.RuleDomains, settings.CustomGameFolders) = before;
                throw;
            }
            _draft.Load(settings);
            UpdateHasChanges();

            // SvoRay's own set was just rebuilt: its rule count in the experts' list moves too.
            await RefreshSetsAsync();
            // A folder of the user's can cover found ones, or stop doing so.
            ScanGames();
        }
        return await base.SaveChangesAsync();
    }

    protected internal override async Task DiscardChangesAsync()
    {
        txtDomain.Clear();
        _draft.Load(_config.SvoRayItem);
        UpdateHasChanges();
        await base.DiscardChangesAsync();
    }

    private void UpdateHasChanges() => SetHasChanges(_draft.HasChanges || txtDomain.Text.TrimEx().IsNotEmpty());

    #region Basic: the user's routing choices

    private void SetMode(ESvoRayRoutingMode mode)
    {
        if (!_syncing)
        {
            _draft.Mode = mode;
        }
    }

    private void ShowDraft()
    {
        _syncing = true;
        try
        {
            togServerRouting.IsChecked = _draft.UseServerRouting;
            togBypassTorrents.IsChecked = _draft.BypassTorrents;
            rdoBypassListed.IsChecked = _draft.Mode == ESvoRayRoutingMode.BypassListed;
            rdoProxyListed.IsChecked = _draft.Mode == ESvoRayRoutingMode.ProxyListed;
            rdoListOff.IsChecked = _draft.Mode == ESvoRayRoutingMode.ListOff;
        }
        finally
        {
            _syncing = false;
        }
        var empty = _draft.Domains.Count == 0;
        txtEmptyList.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        lstDomains.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        btnClearDomains.IsEnabled = !empty;

        // Switched off, the list is kept and still edited, but said not to apply and dimmed.
        var listOff = _draft.Mode == ESvoRayRoutingMode.ListOff;
        bdListOff.Visibility = listOff ? Visibility.Visible : Visibility.Collapsed;
        bdDomains.Opacity = listOff ? 0.55 : 1;

        ShowGameFolders(recheck: false);
    }

    /// <summary>
    /// The user's own folders with their paths and whether each is still there. Checked again only
    /// when the list changed or <paramref name="recheck"/> asks for it: the draft says it changed
    /// for every domain too.
    /// </summary>
    private void ShowGameFolders(bool recheck)
    {
        if (!recheck && _gameFolderLines is { } shown
            && shown.Select(line => line.Path).SequenceEqual(_draft.GameFolders, StringComparer.Ordinal))
        {
            return;
        }
        _gameFolderLines = _draft.GameFolders.Select(SvoRayFolderLine.Check).ToList();
        lstGameFolders.ItemsSource = _gameFolderLines;
    }

    private void ClearDomains()
    {
        var count = _draft.Domains.Count;
        if (count == 0
            || !SvoRayConfirmWindow.Ask(Window.GetWindow(this)!, string.Format(ResUI.SvoRayClearDomainListQuestion, count), ResUI.SvoRayClearDomainList))
        {
            return;
        }

        ShowStatus(string.Format(ResUI.SvoRayDomainListCleared, _draft.ClearDomains()), false);
    }

    private bool AddDomain()
    {
        var parsed = SvoRayRoutingHandler.ParseDomains(txtDomain.Text);
        if (parsed.Count == 0)
        {
            ShowStatus(ResUI.SvoRayEnterDomain, true);
            return false;
        }

        var added = _draft.AddDomains(parsed);
        if (added == 0)
        {
            ShowStatus(parsed.Count == 1
                ? string.Format(ResUI.SvoRayDomainAlreadyListed, parsed[0])
                : ResUI.SvoRayAllDomainsAlreadyListed, true);
            return false;
        }

        txtDomain.Clear();
        txtDomain.Focus();
        var text = string.Format(ResUI.SvoRayAddedCount, added);
        var skipped = parsed.Count - added;
        ShowStatus(skipped > 0 ? text + string.Format(ResUI.SvoRaySkippedCountSuffix, skipped) : text, false);
        return true;
    }

    /// <remarks>
    /// The built-in set is applied first and the maintained one is merged on top of it, so the
    /// button does its job without a network connection and only improves on it with one.
    /// </remarks>
    private async Task AddRussiaPresetAsync()
    {
        var (added, switched) = _draft.AddRussiaPreset();

        btnRussiaPreset.IsEnabled = false;
        ShowStatus(ResUI.SvoRayCheckingRussiaList, false);
        List<string> maintained;
        try
        {
            maintained = await SvoRayRoutingHandler.DownloadRussiaListAsync();
        }
        finally
        {
            btnRussiaPreset.IsEnabled = true;
        }

        added += _draft.AddDomains(maintained);

        var message = added == 0
            ? ResUI.SvoRayPresetAlreadyListed
            : string.Format(ResUI.SvoRayAddedCount, added);
        if (maintained.Count == 0)
        {
            message += ResUI.SvoRayRussiaListDownloadFailedSuffix;
        }
        if (switched)
        {
            message += ResUI.SvoRayRoutingModeChangedSuffix;
        }
        // A list that did not download is a warning; nothing new to add, a remark; otherwise done.
        Shell?.ShowNotice(message, maintained.Count == 0
            ? ESvoRayNoticeKind.Warning
            : added == 0 ? ESvoRayNoticeKind.Info : ESvoRayNoticeKind.Success);
    }

    private void BtnRemoveDomain_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string domain })
        {
            _draft.RemoveDomain(domain);
        }
    }

    private void AddGameFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = ResUI.SvoRayAddGameFolder };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true || dialog.FolderName.IsNullOrEmpty())
        {
            return;
        }

        switch (_draft.TryAddGameFolder(dialog.FolderName))
        {
            case ESvoRayGameFolderAdd.Added:
                ShowStatus(ResUI.SvoRayGameFolderAdded, false);
                break;
            case ESvoRayGameFolderAdd.Missing:
                ShowStatus(ResUI.SvoRayGameFolderMissing, true);
                break;
            case ESvoRayGameFolderAdd.TooBroad:
                ShowStatus(ResUI.SvoRayGameFolderTooBroad, true);
                break;
            case ESvoRayGameFolderAdd.AlreadyListed:
                ShowStatus(ResUI.SvoRayGameFolderAlreadyListed, true);
                break;
            default:
                ShowStatus(ResUI.SvoRayGameFolderSvoRay, true);
                break;
        }
    }

    private void BtnRemoveGameFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string folder })
        {
            _draft.RemoveGameFolder(folder);
        }
    }

    /// <summary>
    /// "Open folder" of a game folder, the button or the path's menu: Explorer with the user's
    /// rights (SvoRayFolderOpener checks the path first). A folder that has gone since the list
    /// was built is said so, and both lists are checked again.
    /// </summary>
    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string folder })
        {
            return;
        }
        switch (SvoRayFolderOpener.Open(folder))
        {
            case ESvoRayFolderOpen.Opened:
                break;

            case ESvoRayFolderOpen.NotFound:
                ShowStatus(ResUI.SvoRayFolderGone, true);
                ShowGameFolders(recheck: true);
                ScanGames();
                break;

            default:
                ShowStatus(ResUI.SvoRayFolderOpenFailed, true);
                break;
        }
    }

    private void MenuCopyPath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string folder } && folder.IsNotEmpty())
        {
            WindowsUtils.SetClipboardData(folder);
            ShowStatus(ResUI.SvoRayPathCopied, false);
        }
    }

    /// <summary>
    /// Fills the "found automatically" list off the UI thread: the scan reads the registry and the
    /// launchers' files, and checks every folder on disk. It is the call the routing makes on
    /// connect, with the saved folders of the user, so the list shows what the rule gets. The
    /// previous list stays up while a new scan runs; only the first one says it is looking. The
    /// refresh button runs it again, for a game installed while the page is open.
    /// </summary>
    private async void ScanGames()
    {
        var scan = ++_gamesScan;
        if (lstFoundGames.ItemsSource is null)
        {
            txtFoundGamesState.Text = ResUI.SvoRayFoundGamesSearching;
            txtFoundGamesState.Visibility = Visibility.Visible;
        }
        btnRescanGames.IsEnabled = false;

        var custom = _config.SvoRayItem.CustomGameFolders?.ToList() ?? [];
        List<SvoRayGameFolder> found;
        Dictionary<string, SvoRayFolderLine> lines;
        try
        {
            (found, lines) = await Task.Run(() =>
            {
                var folders = SvoRayGames.FindGameFolderDetails(custom);
                // The disk is checked here too, not on the UI thread: a folder per line.
                var checkedLines = new Dictionary<string, SvoRayFolderLine>(StringComparer.Ordinal);
                foreach (var folder in folders.Where(folder => !folder.IsCustom))
                {
                    checkedLines[folder.Path] = SvoRayFolderLine.Check(folder.Path);
                }
                return (folders, checkedLines);
            });
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay found games", ex);
            found = [];
            lines = [];
        }
        if (scan != _gamesScan)
        {
            return;
        }
        btnRescanGames.IsEnabled = true;

        // Named, grouped and sorted here, in the language of the window.
        var rows = SvoRayGames.FoundGames(found, path => lines.TryGetValue(path, out var line) ? line : SvoRayFolderLine.Check(path))
            .Select(game => new FoundGameRow(game))
            .ToList();
        lstFoundGames.ItemsSource = rows;
        lstFoundGames.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        txtFoundGamesState.Text = ResUI.SvoRayFoundGamesEmpty;
        txtFoundGamesState.Visibility = rows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    #endregion Basic: the user's routing choices

    #region For experts: v2rayN's rule sets

    /// <summary>
    /// A fresh view model each time the list is shown, so sets changed in the classic interface
    /// meanwhile show as they are. Only its list and set commands are used: its domain strategy
    /// properties save themselves on change, so the page binds the strategies itself.
    /// </summary>
    private void LoadSets()
    {
        if (_sets is not null)
        {
            _sets.RoutingItems.CollectionChanged -= RoutingItems_CollectionChanged;
            _setsInteraction?.Dispose();
        }

        _sets = new RoutingSettingViewModel();
        _sets.RoutingItems.CollectionChanged += RoutingItems_CollectionChanged;
        _setsInteraction = _sets.ShowYesNoInteraction.RegisterHandler(interaction => interaction.SetOutput(_confirmed));
        ShowSetRows();
    }

    private void RoutingItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => ShowSetRows();

    private void ShowSetRows()
    {
        lstRoutingSets.ItemsSource = _sets?.RoutingItems
            .Select(model => new RoutingSetRow(model, SvoRayRoutingSets.IsAutomatic(model, _config.SvoRayItem)))
            .ToList();
    }

    private async Task RefreshSetsAsync()
    {
        if (_sets is not null)
        {
            await _sets.RefreshRoutingItems();
        }
    }

    /// <summary>The window's routing menu, and the core when the change touches what it runs.</summary>
    private async Task AfterSetsChangedAsync(bool affectsCore)
    {
        try
        {
            if (Host is { } host)
            {
                await host.RoutingSetsChangedAsync(affectsCore);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay routing sets", ex);
            ShowStatus(ResUI.SvoRayRoutingSaveFailed, true);
        }
        await RefreshSetsAsync();
    }

    private async void LstRoutingSets_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // A click on the row opens the set; its menu button does its own thing.
        for (var element = e.OriginalSource as DependencyObject; element is not null && element != lstRoutingSets;
             element = VisualTreeHelper.GetParent(element))
        {
            if (element is ButtonBase)
            {
                return;
            }
            if (element is ListBoxItem { DataContext: RoutingSetRow row })
            {
                await OpenSetAsync(row);
                return;
            }
        }
    }

    private void BtnSetMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RoutingSetRow row } button)
        {
            return;
        }

        var menu = RoutingUi.Menu(button);
        if (!row.Model.IsActive)
        {
            RoutingUi.Item(menu, ResUI.menuRoutingAdvancedSetDefault, async () => await SetActiveAsync(row));
        }
        RoutingUi.Item(menu, row.IsAutomatic ? ResUI.SvoRayRoutingSetView : ResUI.SvoRayRoutingSetEdit, async () => await OpenSetAsync(row));
        RoutingUi.Item(menu, ResUI.SvoRayRoutingSetCopy, async () => await CopySetAsync(row.Model.Id));
        if (!row.IsAutomatic)
        {
            RoutingUi.Separator(menu);
            RoutingUi.Item(menu, ResUI.SvoRayRemove, async () => await RemoveSetAsync(row));
        }
        menu.IsOpen = true;
    }

    private async Task SetActiveAsync(RoutingSetRow row)
    {
        if (_sets is null)
        {
            return;
        }
        if (row.IsAutomatic)
        {
            // Its rules may be older than the settings and the subscription: rebuilt, as on connect.
            try
            {
                if (Host is { } host)
                {
                    await host.ApplyRoutingAsync(reloadCore: true);
                }
            }
            catch (Exception ex)
            {
                Logging.SaveLog("SvoRay routing sets", ex);
                ShowStatus(ResUI.SvoRayRoutingSaveFailed, true);
                return;
            }
            await RefreshSetsAsync();
            ShowStatus(string.Format(ResUI.SvoRayRoutingSetActivated, row.Title), false);
            return;
        }

        _sets.SelectedSource = row.Model;
        await _sets.RoutingAdvancedSetDefault();
        await AfterSetsChangedAsync(affectsCore: true);
        // SvoRay switches its own set back on (SvoRayRoutingHandler.ApplyAsync) on connect, on a
        // routing save and with game mode; better said now than discovered later.
        ShowStatus(string.Format(ResUI.SvoRayRoutingSetActivated, row.Title) + ResUI.SvoRayRoutingSetActivatedUntilConnectSuffix, false);
    }

    private async Task RemoveSetAsync(RoutingSetRow row)
    {
        if (_sets is null || row.IsAutomatic)
        {
            return;
        }
        if (!SvoRayConfirmWindow.Ask(Window.GetWindow(this)!, string.Format(ResUI.SvoRayRoutingSetRemoveQuestion, row.Title), ResUI.SvoRayRemove))
        {
            return;
        }

        _sets.SelectedSource = row.Model;
        _sets.SelectedSources = [row.Model];
        _confirmed = true;
        try
        {
            await _sets.RoutingAdvancedRemoveAsync();
        }
        finally
        {
            _confirmed = false;
        }
        await AfterSetsChangedAsync(affectsCore: row.Model.IsActive);
        ShowStatus(string.Format(ResUI.SvoRayRoutingSetRemoved, row.Title), false);
    }

    private async Task ImportBuiltinSetsAsync()
    {
        if (_sets is null)
        {
            return;
        }
        btnImportBuiltinSets.IsEnabled = false;
        try
        {
            await _sets.RoutingAdvancedImportRulesCmd.Execute().ToTask();
        }
        finally
        {
            btnImportBuiltinSets.IsEnabled = true;
        }
        await AfterSetsChangedAsync(affectsCore: false);
        ShowStatus(ResUI.SvoRayRoutingBuiltinImported, false);
    }

    private async Task CopySetAsync(string? id)
    {
        var source = await AppManager.Instance.GetRoutingItem(id ?? string.Empty);
        if (source is null)
        {
            return;
        }
        var copy = await SvoRayRoutingSets.CopyAsync(_config, source, ResUI.SvoRayRoutingCopyWord);
        if (copy is null)
        {
            ShowStatus(ResUI.SvoRayRoutingSaveFailed, true);
            return;
        }
        await AfterSetsChangedAsync(affectsCore: false);
        ShowStatus(string.Format(ResUI.SvoRayRoutingSetCopied, copy.Remarks), false);
        OpenSetEditor(copy, readOnly: false);
    }

    private async Task OpenSetAsync(RoutingSetRow row)
    {
        var item = await AppManager.Instance.GetRoutingItem(row.Model.Id);
        if (item is null)
        {
            await RefreshSetsAsync();
            return;
        }
        OpenSetEditor(item, SvoRayRoutingSets.IsAutomatic(item, _config.SvoRayItem));
    }

    /// <summary>
    /// A set in the side panel. Its rules open in the same panel over it and come back to it, so
    /// the set's unsaved edits stay while one rule is edited.
    /// </summary>
    private void OpenSetEditor(RoutingItem item, bool readOnly)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        var isNew = item.Id.IsNullOrEmpty();
        var session = new SetSession(isNew ? ResUI.menuRoutingAdvancedAdd : item.Remarks);
        var editor = new RoutingSetEditor(new RoutingRuleSettingViewModel(item), readOnly,
            rule => EditRuleAsync(rule, session));
        session.Editor = editor;

        editor.Saved += async (_, _) =>
        {
            session.Done = true;
            shell.CloseEditor();
            await AfterSetsChangedAsync(affectsCore: item.IsActive);
            ShowStatus(string.Format(ResUI.SvoRayRoutingSetSaved, item.Remarks), false);
        };
        editor.Cancelled += (_, _) =>
        {
            session.Done = true;
            shell.CloseEditor();
        };
        editor.CopyRequested += async (_, _) =>
        {
            session.Done = true;
            shell.CloseEditor();
            await CopySetAsync(item.Id);
        };
        _parked = null;
        ShowSetPanel(session);
    }

    private void ShowSetPanel(SetSession session)
    {
        session.Covered = false;
        Shell?.ShowEditor(session.Title, session.Editor!, () =>
        {
            if (session.Covered || session.Done)
            {
                return;
            }
            AfterPanelClosed(session, () =>
            {
                // Closed with Esc, the close button or a click beside the panel.
                session.Done = true;
                if (session.Editor?.HasChanges == true && !session.Discarded)
                {
                    Shell?.ShowNotice(ResUI.SvoRayRoutingSetNotSaved, ESvoRayNoticeKind.Warning);
                }
            });
        }, () => CanClosePanel(session.Editor!, session.Editor!.HasChanges, () => session.Discarded = true));
    }

    /// <summary>
    /// The view model's own "edit rule" dialog, answered by the rule editor in the side panel:
    /// true once the rule passed the view model's check and was taken, false when the user closed it.
    /// </summary>
    private Task<bool> EditRuleAsync(RoutingRuleDetailsViewModel rule, SetSession session)
    {
        var edit = new RuleEdit(
            rule.Remarks.IsNullOrEmpty() ? ResUI.SvoRayRoutingRuleTitle : rule.Remarks,
            new RoutingRuleEditor(rule));
        edit.Editor.Done += (_, _) => RuleBack(session, edit, taken: true);
        edit.Editor.Cancelled += (_, _) => RuleBack(session, edit, taken: false);
        ShowRulePanel(session, edit);
        return edit.Result.Task;
    }

    private void ShowRulePanel(SetSession session, RuleEdit edit)
    {
        session.Covered = true;
        session.Rule = edit;
        Shell?.ShowEditor(edit.Title, edit.Editor, () =>
        {
            if (edit.Result.Task.IsCompleted)
            {
                return;
            }
            AfterPanelClosed(session, () => RuleBack(session, edit, taken: false));
        }, () => CanClosePanel(edit.Editor, edit.Editor.HasChanges, discarded: null));
    }

    /// <summary>
    /// The shell's "can close" (asked before Esc, the close button, a click beside the panel or
    /// another section closes it). Another section loses nothing here, since the page keeps the
    /// panel with its edits and opens it again on return (AfterPanelClosed), so only a close that
    /// dismisses the panel asks before edits go. Closing a rule goes back to its set; the set's
    /// own edits stay either way.
    /// </summary>
    private bool CanClosePanel(FrameworkElement editor, bool hasChanges, Action? discarded)
    {
        if (!hasChanges || !IsDismissGesture(editor))
        {
            return true;
        }
        if (!SvoRayConfirmWindow.Ask(Window.GetWindow(this)!, ResUI.SvoRayEditorDiscardQuestion, ResUI.SvoRayEditorDiscard))
        {
            return false;
        }
        discarded?.Invoke();
        return true;
    }

    /// <summary>
    /// Esc, or a click on the panel's close button or beside it (all inside the shell's editor
    /// layer); not a pick in the navigation. When unsure, it is taken for a section switch, which
    /// keeps the edits rather than dropping them.
    /// </summary>
    private static bool IsDismissGesture(FrameworkElement editor)
    {
        if (Keyboard.IsKeyDown(Key.Escape))
        {
            return true;
        }
        if (Mouse.DirectlyOver is not Visual over)
        {
            return false;
        }
        for (DependencyObject? element = editor; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is FrameworkElement { Name: "EditorLayer" } layer)
            {
                return ReferenceEquals(layer, over) || layer.IsAncestorOf(over);
            }
        }
        return false;
    }

    /// <summary>The rule is taken or given up; the set comes back.</summary>
    private void RuleBack(SetSession session, RuleEdit edit, bool taken)
    {
        if (!edit.Result.TrySetResult(taken))
        {
            return;
        }
        session.Rule = null;
        // After the shell has finished with the rule's panel.
        Dispatcher.BeginInvoke(() =>
        {
            if (_isShown && !session.Done)
            {
                ShowSetPanel(session);
            }
        });
    }

    /// <summary>
    /// The shell closes the panel for the user (Esc, the close button, a click beside it) and when
    /// another section is shown, which it does before it hides this page. Decided once that is
    /// over: a page that went away parks the set, and its rule if one was open, unsaved edits and
    /// all, and opens them again when it comes back; otherwise the user closed it.
    /// </summary>
    private void AfterPanelClosed(SetSession session, Action closedByUser)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (session.Done || session.Rule?.Result.Task.IsCompleted == true)
            {
                return;
            }
            if (_isShown)
            {
                closedByUser();
            }
            else
            {
                _parked = session;
            }
        });
    }

    /// <summary>Opens again the set (and rule) left open when another section was shown.</summary>
    private void ReopenParked()
    {
        if (_parked is not { } session)
        {
            return;
        }
        _parked = null;
        if (session.Done)
        {
            return;
        }
        if (session.Rule is { } edit)
        {
            ShowRulePanel(session, edit);
        }
        else
        {
            ShowSetPanel(session);
        }
    }

    private void ShowStatus(string message, bool isError) => Shell?.ShowStatus(message, isError);

    /// <summary>One set's way through the side panel.</summary>
    private sealed class SetSession(string title)
    {
        public string Title { get; } = title;

        public RoutingSetEditor? Editor { get; set; }

        /// <summary>A rule editor lies over it; its panel closing now is not the set's.</summary>
        public bool Covered { get; set; }

        /// <summary>The rule open over the set, if any.</summary>
        public RuleEdit? Rule { get; set; }

        /// <summary>Saved, cancelled or closed: nothing comes back to it.</summary>
        public bool Done { get; set; }

        /// <summary>The user agreed to drop its edits; no "not saved" notice after.</summary>
        public bool Discarded { get; set; }
    }

    /// <summary>One rule in the panel over its set, until the user takes it or gives it up.</summary>
    private sealed class RuleEdit(string title, RoutingRuleEditor editor)
    {
        public string Title { get; } = title;

        public RoutingRuleEditor Editor { get; } = editor;

        public TaskCompletionSource<bool> Result { get; } = new();
    }

    #endregion For experts: v2rayN's rule sets
}

/// <summary>A game, library or launcher SvoRay found by itself, as the game mode group shows it.</summary>
public sealed class FoundGameRow(SvoRayFoundGame game)
{
    public string Name { get; } = game.Name;

    public string Detail { get; } = game.Detail;

    public Visibility DetailVisibility => Detail.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Its folders, each with its path and an "open" button.</summary>
    public IReadOnlyList<SvoRayFolderLine> Folders { get; } = game.Folders;

    public PackIconKind Icon { get; } = game.Kind switch
    {
        ESvoRayGameFolderKind.Library => PackIconKind.FolderMultipleOutline,
        ESvoRayGameFolderKind.Launcher => PackIconKind.RocketLaunchOutline,
        ESvoRayGameFolderKind.AntiCheat => PackIconKind.ShieldCheckOutline,
        _ => PackIconKind.GamepadVariantOutline,
    };
}

/// <summary>A rule set as the experts' list shows it.</summary>
public sealed class RoutingSetRow(RoutingItemModel model, bool isAutomatic)
{
    public RoutingItemModel Model { get; } = model;

    /// <summary>SvoRay writes this set itself: it is only shown and copied.</summary>
    public bool IsAutomatic { get; } = isAutomatic;

    public string Title => Model.Remarks.IsNullOrEmpty() ? ResUI.SvoRayRoutingSetUnnamed : Model.Remarks;

    public string Detail => IsAutomatic
        ? string.Format(ResUI.SvoRayRoutingSetRuleCount, Model.RuleNum) + " · " + ResUI.SvoRayRoutingSetAutomatic
        : string.Format(ResUI.SvoRayRoutingSetRuleCount, Model.RuleNum);

    public PackIconKind Icon => IsAutomatic ? PackIconKind.AutoFix : PackIconKind.FormatListBulleted;

    public string? IconTip => IsAutomatic ? ResUI.SvoRayRoutingSetAutomatic : null;

    public Brush IconBrush => Model.IsActive ? SvoRayPalette.Accent : SvoRayPalette.TextSecondary;

    public Visibility ActiveVisibility => Model.IsActive ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// SvoRay switches its own set back on (SvoRayRoutingHandler.ApplyAsync) on connect, on a
    /// routing save and with game mode, so another active set is said to be active for now.
    /// </summary>
    public string ActiveText => IsAutomatic ? ResUI.SvoRayRoutingSetActive : ResUI.SvoRayRoutingSetActiveUntilConnect;

    public string? ActiveTip => IsAutomatic ? null : ResUI.SvoRayRoutingSetActiveTemporaryTip;
}
