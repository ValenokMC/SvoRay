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

    /// <summary>The answer the rule-set view model's own yes/no question gets: the page asked already.</summary>
    private bool _confirmed;

    public RoutingPage()
    {
        // v2rayN's domain strategies are config fields: they go through the binder and the save
        // bar (page contract, point 5), not through RoutingSettingViewModel's own auto-save.
        Settings = BindSettings(DomainStrategyKey, DomainStrategy4SingboxKey);
        InitializeComponent();
        DataContext = this;
        SvoRayPanelDialogs.EnsureInstalled();

        lstDomains.ItemsSource = _draft.Domains;
        lstGameFolders.ItemsSource = _draft.GameFolders;
        _draft.Changed += (_, _) =>
        {
            ShowDraft();
            SetHasChanges(_draft.HasChanges);
        };
        ShowDraft();

        togServerRouting.Click += (_, _) => _draft.UseServerRouting = togServerRouting.IsChecked == true;
        rdoBypassListed.Checked += (_, _) => SetMode(ESvoRayRoutingMode.BypassListed);
        rdoProxyListed.Checked += (_, _) => SetMode(ESvoRayRoutingMode.ProxyListed);

        btnAddDomain.Click += (_, _) => AddDomain();
        btnRussiaPreset.Click += async (_, _) => await AddRussiaPresetAsync();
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

        // The strategies first: the rebuild below then reloads with them in place.
        if (!await base.SaveChangesAsync())
        {
            return false;
        }
        if (_draft.HasChanges)
        {
            _draft.ApplyTo(_config.SvoRayItem);
            await host.ApplyRoutingAsync();
            _draft.Load(_config.SvoRayItem);
            SetHasChanges(false);

            // SvoRay's own set was just rebuilt: its rule count in the experts' list moves too.
            await RefreshSetsAsync();
        }
        return true;
    }

    protected internal override async Task DiscardChangesAsync()
    {
        txtDomain.Clear();
        _draft.Load(_config.SvoRayItem);
        SetHasChanges(false);
        await base.DiscardChangesAsync();
    }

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
            rdoBypassListed.IsChecked = _draft.Mode == ESvoRayRoutingMode.BypassListed;
            rdoProxyListed.IsChecked = _draft.Mode == ESvoRayRoutingMode.ProxyListed;
        }
        finally
        {
            _syncing = false;
        }
        txtEmptyList.Visibility = _draft.Domains.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        lstDomains.Visibility = _draft.Domains.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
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
        ShowStatus(message, false);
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
        _sets.SelectedSource = row.Model;
        await _sets.RoutingAdvancedSetDefault();
        await AfterSetsChangedAsync(affectsCore: true);
        // On connect SvoRay switches its own set back on (SvoRayService.PrepareAsync), so another
        // set lasts until then; better said now than discovered later.
        ShowStatus(string.Format(ResUI.SvoRayRoutingSetActivated, row.Title)
            + (row.IsAutomatic ? string.Empty : ResUI.SvoRayRoutingSetActivatedUntilConnectSuffix), false);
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
            // Closed with Esc, the close button or a click beside the panel.
            session.Done = true;
            if (session.Editor?.HasChanges == true)
            {
                ShowStatus(ResUI.SvoRayRoutingSetNotSaved, false);
            }
        });
    }

    /// <summary>
    /// The view model's own "edit rule" dialog, answered by the rule editor in the side panel:
    /// true once the rule passed the view model's check and was taken, false when the panel went.
    /// </summary>
    private Task<bool> EditRuleAsync(RoutingRuleDetailsViewModel rule, SetSession session)
    {
        var result = new TaskCompletionSource<bool>();
        var editor = new RoutingRuleEditor(rule);

        void Back(bool taken)
        {
            if (!result.TrySetResult(taken))
            {
                return;
            }
            // After the shell has finished closing this one; not when the page itself went away.
            Dispatcher.BeginInvoke(() =>
            {
                if (_isShown && !session.Done)
                {
                    ShowSetPanel(session);
                }
            });
        }

        editor.Done += (_, _) => Back(true);
        editor.Cancelled += (_, _) => Back(false);
        session.Covered = true;
        Shell?.ShowEditor(rule.Remarks.IsNullOrEmpty() ? ResUI.SvoRayRoutingRuleTitle : rule.Remarks, editor, () => Back(false));
        return result.Task;
    }

    private void ShowStatus(string message, bool isError) => Shell?.ShowStatus(message, isError);

    /// <summary>One set's way through the side panel.</summary>
    private sealed class SetSession(string title)
    {
        public string Title { get; } = title;

        public RoutingSetEditor? Editor { get; set; }

        /// <summary>A rule editor lies over it; its panel closing now is not the set's.</summary>
        public bool Covered { get; set; }

        /// <summary>Saved, cancelled or closed: nothing comes back to it.</summary>
        public bool Done { get; set; }
    }

    #endregion For experts: v2rayN's rule sets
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
    /// SvoRay switches its own set back on at every connect (SvoRayRoutingHandler.ApplyAsync), so
    /// another active set is said to last until then.
    /// </summary>
    public string ActiveText => IsAutomatic ? ResUI.SvoRayRoutingSetActive : ResUI.SvoRayRoutingSetActiveUntilConnect;
}
