using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;
using Point = System.Windows.Point;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The Servers section (plan section 2.2): v2rayN's server table as SvoRay rows, with its menus.
/// </summary>
/// <remarks>
/// The page drives the ProfilesViewModel of MainWindowViewModel - the same instance, the same
/// commands and the same state (Config.SubIndexId, the search filter) as the classic interface,
/// so nothing about servers is done twice. Its interactions (questions, file dialogs, clipboard,
/// sharing) are answered by this page while it is shown: ReactiveUI asks the newest handler first.
/// The selection is the list's; it is handed to the view model right before each command.
/// Editing a server opens ServerEditor / CustomServerEditor in the window's side panel, around
/// v2rayN's AddServerViewModel / AddServer2ViewModel; policy groups and proxy chains still open
/// AddGroupServerWindow.
/// </remarks>
public partial class ServersPage
{
    private readonly Config _config;
    private readonly ServerRowTextConverter _rowText;
    private readonly DispatcherTimer _searchTimer;
    private readonly ContextMenu _rowContextMenu;

    private MainWindowViewModel? _main;
    private ProfilesViewModel? _vm;
    private ListCollectionView? _view;
    private MultipleDisposable? _shown;

    private List<SvoRayServerChip> _chips = [];
    private SvoRayServerChip? _chip;
    private HashSet<string> _subIds = [];
    private bool _updatingChips;

    /// <summary>The servers to select again once the list comes back after a command.</summary>
    private HashSet<string>? _keepSelection;

    /// <summary>A server just added in the panel, checked once the list is back (it may have become the default).</summary>
    private string? _reloadIfDefault;

    /// <summary>The question the next ShowYesNoInteraction asks instead of v2rayN's generic one.</summary>
    private string? _pendingQuestion;

    private Point _dragStart;
    private ProfileItemModel? _dragItem;

    public ServersPage()
    {
        InitializeComponent();
        _config = AppManager.Instance.Config;
        _rowText = (ServerRowTextConverter)Resources["Servers.RowText"];

        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _searchTimer.Tick += (_, _) => ApplySearch();

        _rowContextMenu = NewMenu();
        lstServers.ContextMenu = _rowContextMenu;
        lstServers.ContextMenuOpening += LstServers_ContextMenuOpening;
        lstServers.SelectionChanged += (_, _) => UpdateSelectionBar();
        lstServers.PreviewKeyDown += LstServers_PreviewKeyDown;
        lstServers.MouseDoubleClick += LstServers_MouseDoubleClick;
        lstChips.SelectionChanged += LstChips_SelectionChanged;

        txtSearch.TextChanged += (_, _) =>
        {
            _searchTimer.Stop();
            _searchTimer.Start();
        };
        btnAdd.Click += (_, _) => OpenMenu(btnAdd, FillAddMenu);
        btnCheckAll.Click += async (_, _) => await CheckAllAsync();
        btnListMenu.Click += (_, _) => OpenMenu(btnListMenu, FillListMenu);
        btnSelectionMenu.Click += (_, _) => OpenMenu(btnSelectionMenu, FillServerMenu);
        btnClearSelection.Click += (_, _) => lstServers.UnselectAll();
        PreviewKeyDown += Page_PreviewKeyDown;

        if (_config.UiItem.EnableDragDropSort)
        {
            lstServers.AllowDrop = true;
            lstServers.PreviewMouseLeftButtonDown += LstServers_PreviewMouseLeftButtonDown;
            lstServers.MouseMove += LstServers_MouseMove;
            lstServers.Drop += LstServers_Drop;
        }
    }

    #region Page contract

    protected internal override void OnShown()
    {
        if (!EnsureViewModel())
        {
            return;
        }

        _shown?.Dispose();
        _shown = new MultipleDisposable();
        RegisterHandlers(_shown);
        _ = RebuildChipsAsync();
        _ = _vm!.RefreshServers();
        UpdateEmptyState();
    }

    protected internal override void OnHidden()
    {
        _searchTimer.Stop();
        _shown?.Dispose();
        _shown = null;
    }

    private bool EnsureViewModel()
    {
        if (_vm is not null)
        {
            return true;
        }
        if (Shell is not IViewFor<MainWindowViewModel> { ViewModel: { } main })
        {
            return false;
        }

        _main = main;
        _vm = main.ProfilesViewModel;
        // A view of its own: the default view of ProfileItems is the classic table's.
        _view = new ListCollectionView(_vm.ProfileItems) { Filter = IsShownInChip };
        lstServers.ItemsSource = _view;
        _vm.SubItems.CollectionChanged += (_, _) => _ = RebuildChipsAsync();
        ((INotifyCollectionChanged)_view).CollectionChanged += (_, _) => UpdateEmptyState();
        txtSearch.Text = _vm.ServerFilter ?? string.Empty;
        _searchTimer.Stop();
        return true;
    }

    /// <summary>The view model's questions and dialogs, answered in SvoRay's look while the page is shown.</summary>
    private void RegisterHandlers(MultipleDisposable disposables)
    {
        var vm = _vm!;

        vm.ShowYesNoInteraction.RegisterHandler(interaction =>
        {
            var question = _pendingQuestion ?? interaction.Input;
            _pendingQuestion = null;
            interaction.SetOutput(Confirm(question));
        }).DisposeWith(disposables);

        vm.SaveFileDialogInteraction.RegisterHandler(async interaction =>
        {
            if (UI.SaveFileDialog(out var fileName, "Config|*.json") != true)
            {
                interaction.SetOutput(false);
                return;
            }
            await vm.Export2ClientConfigResult(fileName, interaction.Input);
            interaction.SetOutput(true);
        }).DisposeWith(disposables);

        vm.SetClipboardDataInteraction.RegisterHandler(interaction =>
        {
            WindowsUtils.SetClipboardData(interaction.Input);
            interaction.SetOutput(RxVoid.Default);
        }).DisposeWith(disposables);

        vm.ProfilesFocusInteraction.RegisterHandler(interaction =>
        {
            if (!txtSearch.IsKeyboardFocusWithin && !lstChips.IsKeyboardFocusWithin)
            {
                FocusList();
            }
            interaction.SetOutput(RxVoid.Default);
        }).DisposeWith(disposables);

        vm.ShareServerInteraction.RegisterHandler(interaction =>
        {
            if (interaction.Input.IsNotEmpty())
            {
                ShowShare(interaction.Input);
            }
            interaction.SetOutput(RxVoid.Default);
        }).DisposeWith(disposables);

        vm.DispatcherRefreshServersBizInteraction.RegisterHandler(interaction =>
        {
            Dispatcher.Invoke(AfterRefresh, DispatcherPriority.Normal);
            interaction.SetOutput(RxVoid.Default);
        }).DisposeWith(disposables);

        // v2rayN's notices go to the classic interface's snackbar, which is hidden here. Their
        // outcome is not known here, so only the known confirmations get a check mark.
        AppEvents.SendSnackMsgRequested
            .AsObservable()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(message => Shell?.ShowNotice(message, SvoRayNotice.KindOfV2rayN(message)))
            .DisposeWith(disposables);
    }

    #endregion Page contract

    #region Chips and search

    private async Task RebuildChipsAsync()
    {
        if (_vm is null)
        {
            return;
        }

        var subs = _vm.SubItems.Where(sub => sub.Id.IsNotEmpty()).ToList();
        _subIds = subs.Select(sub => sub.Id).ToHashSet();
        var hasStandalone = await HasStandaloneAsync();

        _chips = SvoRayServerRows.Chips(subs, hasStandalone, ResUI.AllGroupServers, ResUI.SvoRayStandaloneServers);
        _rowText.SourceLabels = _chips
            .Where(chip => chip.Kind == ESvoRayServerChipKind.Subscription)
            .ToDictionary(chip => chip.SubId!, chip => chip.Title);

        var current = _config.SubIndexId.IsNotEmpty()
            ? _chips.FirstOrDefault(chip => chip.SubId == _config.SubIndexId)
            : _chip?.Kind == ESvoRayServerChipKind.Standalone
                ? _chips.FirstOrDefault(chip => chip.Kind == ESvoRayServerChipKind.Standalone)
                : null;
        current ??= _chips[0];

        _updatingChips = true;
        try
        {
            lstChips.ItemsSource = _chips;
            lstChips.SelectedItem = current;
        }
        finally
        {
            _updatingChips = false;
        }
        // A single «All» chip says nothing: there is one source.
        lstChips.Visibility = _chips.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ApplyChip(current, refresh: false);
    }

    private void LstChips_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingChips || lstChips.SelectedItem is not SvoRayServerChip chip)
        {
            return;
        }
        ApplyChip(chip, refresh: true);
    }

    /// <summary>
    /// Narrows the list to a chip: a subscription through v2rayN's own SelectedSub (which loads
    /// that subscription's servers), «All» and the standalone servers through «All» plus, for the
    /// latter, this page's filter.
    /// </summary>
    private void ApplyChip(SvoRayServerChip chip, bool refresh)
    {
        if (_vm is null || _view is null)
        {
            return;
        }

        _chip = chip;
        _rowText.ShowSource = chip.Kind == ESvoRayServerChipKind.All;
        var subIndexId = SvoRayServerRows.SubIndexIdFor(chip);
        var target = _vm.SubItems.FirstOrDefault(sub => (sub.Id ?? string.Empty) == subIndexId);
        if (refresh && target is not null && !ReferenceEquals(_vm.SelectedSub, target))
        {
            // ProfilesViewModel saves the choice in Config.SubIndexId and loads that list.
            _vm.SelectedSub = target;
        }
        _view.Refresh();
        UpdateEmptyState();
    }

    private bool IsShownInChip(object item) =>
        item is ProfileItemModel profile
        && (_chip?.Kind != ESvoRayServerChipKind.Standalone || SvoRayServerRows.IsStandalone(profile, _subIds));

    private bool InStandaloneChip => _chip?.Kind == ESvoRayServerChipKind.Standalone;

    private void ApplySearch()
    {
        _searchTimer.Stop();
        if (_vm is null)
        {
            return;
        }
        var text = txtSearch.Text.Trim();
        if (text == (_vm.ServerFilter ?? string.Empty))
        {
            return;
        }
        // v2rayN filters by name and address in its query; an empty filter reloads by itself.
        _vm.ServerFilter = text;
        if (text.IsNotEmpty())
        {
            _ = _vm.RefreshServers();
        }
    }

    #endregion Chips and search

    #region List

    /// <summary>The list came back from v2rayN: keep the selection the user had, else v2rayN's choice.</summary>
    private void AfterRefresh()
    {
        if (_vm is null || _view is null)
        {
            return;
        }

        var keep = _keepSelection;
        _keepSelection = null;
        var rows = _view.Cast<ProfileItemModel>().ToList();
        var again = keep is null ? [] : rows.Where(row => keep.Contains(row.IndexId)).ToList();
        if (again.Count > 0)
        {
            lstServers.SelectedItems.Clear();
            foreach (var row in again)
            {
                lstServers.SelectedItems.Add(row);
            }
            lstServers.ScrollIntoView(again[0]);
        }
        else if (_vm.SelectedProfile is { } selected && rows.Contains(selected))
        {
            lstServers.SelectedItem = selected;
            lstServers.ScrollIntoView(selected);
        }
        UpdateEmptyState();
        _ = RefreshStandaloneChipAsync();

        // A server added from the panel: the refresh above (GetProfileItemsEx) makes it the
        // default when there was none; then the core reloads with it, as after v2rayN's AddServerAsync.
        if (_reloadIfDefault is { } added)
        {
            _reloadIfDefault = null;
            if (added == _config.IndexId)
            {
                _vm.ReloadRequested.Publish();
            }
        }
    }

    /// <summary>A server moved out of every subscription (or into one) adds or drops the standalone chip.</summary>
    private async Task RefreshStandaloneChipAsync()
    {
        var hasStandalone = await HasStandaloneAsync();
        if (hasStandalone != _chips.Any(chip => chip.Kind == ESvoRayServerChipKind.Standalone))
        {
            await RebuildChipsAsync();
        }
    }

    /// <summary>
    /// Whether some server belongs to no subscription. Without any subscription every server is
    /// such a one and «All» already shows them, so there is no chip for them and no query.
    /// </summary>
    private async Task<bool> HasStandaloneAsync()
    {
        if (_subIds.Count == 0)
        {
            return false;
        }
        var all = await AppManager.Instance.ProfileModels(string.Empty, string.Empty) ?? [];
        return all.Any(profile => SvoRayServerRows.IsStandalone(profile, _subIds));
    }

    private void UpdateEmptyState()
    {
        if (_view is null)
        {
            return;
        }
        var empty = _view.IsEmpty;
        bdEmpty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        txtEmpty.Text = txtSearch.Text.Trim().IsNotEmpty() || InStandaloneChip || _chip?.Kind == ESvoRayServerChipKind.Subscription
            ? ResUI.SvoRayServersNothingFound
            : ResUI.SvoRayServersEmpty;
    }

    private void UpdateSelectionBar()
    {
        var count = lstServers.SelectedItems.Count;
        bdSelection.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        txtSelection.Text = string.Format(ResUI.SvoRayServersSelected, count);
    }

    private List<ProfileItemModel> SelectedRows()
    {
        if (_view is null)
        {
            return [];
        }
        var selected = lstServers.SelectedItems.Cast<ProfileItemModel>().ToHashSet();
        // In list order, as v2rayN's commands expect.
        return _view.Cast<ProfileItemModel>().Where(selected.Contains).ToList();
    }

    /// <summary>
    /// Hands the list's selection to the view model, the way the classic table does on every
    /// selection change. SelectedProfile goes first: the classic table follows it and would
    /// otherwise reset SelectedProfiles to that one server.
    /// </summary>
    private bool SyncSelection(bool keep = true)
    {
        if (_vm is null)
        {
            return false;
        }
        var selected = SelectedRows();
        if (selected.Count == 0)
        {
            Shell?.ShowStatus(ResUI.PleaseSelectServer, true);
            return false;
        }
        var primary = lstServers.SelectedItem as ProfileItemModel;
        if (primary is null || !selected.Contains(primary))
        {
            primary = selected[0];
        }
        if (!ReferenceEquals(_vm.SelectedProfile, primary))
        {
            _vm.SelectedProfile = primary;
        }
        _vm.SelectedProfiles = selected;
        _keepSelection = keep ? selected.Select(row => row.IndexId).ToHashSet() : null;
        return true;
    }

    private ProfileItemModel? PrimaryRow() =>
        lstServers.SelectedItem as ProfileItemModel ?? SelectedRows().FirstOrDefault();

    private void FocusList()
    {
        if (lstServers.SelectedItem is { } item
            && lstServers.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container)
        {
            container.Focus();
            return;
        }
        lstServers.Focus();
    }

    private void LstServers_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || FindAncestor<ButtonBase>(e.OriginalSource as DependencyObject) is not null
            || FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is null)
        {
            return;
        }
        e.Handled = true;
        if (_config.UiItem.DoubleClick2Activate)
        {
            _ = MakeActiveAsync();
        }
        else
        {
            _ = EditSelectedAsync();
        }
    }

    private void RowMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ProfileItemModel row } button)
        {
            return;
        }
        if (!lstServers.SelectedItems.Contains(row))
        {
            lstServers.SelectedItem = row;
        }
        OpenMenu(button, FillServerMenu);
    }

    private void LstServers_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (lstServers.SelectedItems.Count == 0)
        {
            e.Handled = true;
            return;
        }
        _rowContextMenu.Items.Clear();
        FillServerMenu(_rowContextMenu);
    }

    #endregion List

    #region Keyboard

    private void Page_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        var inText = Keyboard.FocusedElement is TextBoxBase;

        if (ctrl && e.Key == Key.F)
        {
            txtSearch.Focus();
            txtSearch.SelectAll();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.V && !inText)
        {
            _ = AddFromClipboardAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (txtSearch.IsKeyboardFocusWithin && txtSearch.Text.Length > 0)
            {
                txtSearch.Clear();
                e.Handled = true;
            }
            // Esc stops a running check, as in v2rayN; with nothing running it does nothing.
            _vm?.ServerSpeedtestStop();
        }
    }

    /// <summary>The shortcuts of v2rayN's server table, on the list.</summary>
    private void LstServers_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // A row's "…" button keeps Enter and Space for itself.
        if (Keyboard.FocusedElement is TextBoxBase or ButtonBase)
        {
            return;
        }

        var handled = true;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.A:
                    lstServers.SelectAll();
                    break;

                case Key.C:
                    _ = CopyLinkAsync();
                    break;

                case Key.D:
                    _ = EditSelectedAsync();
                    break;

                case Key.O:
                    _ = TestAsync(ESpeedActionType.Tcping);
                    break;

                case Key.R:
                    _ = TestAsync(ESpeedActionType.Realping);
                    break;

                case Key.T:
                    _ = TestAsync(ESpeedActionType.Speedtest);
                    break;

                case Key.E:
                    _ = TestAllMixedAsync();
                    break;

                default:
                    handled = false;
                    break;
            }
        }
        else if (Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    _ = MakeActiveAsync();
                    break;

                case Key.Delete:
                case Key.Back:
                    _ = DeleteAsync();
                    break;

                case Key.T:
                    _ = MoveAsync(EMove.Top);
                    break;

                case Key.U:
                    _ = MoveAsync(EMove.Up);
                    break;

                case Key.D:
                    _ = MoveAsync(EMove.Down);
                    break;

                case Key.B:
                    _ = MoveAsync(EMove.Bottom);
                    break;

                default:
                    handled = false;
                    break;
            }
        }
        else
        {
            handled = false;
        }
        e.Handled = handled;
    }

    #endregion Keyboard

    #region Menus

    private ContextMenu NewMenu()
    {
        return new ContextMenu { Style = (Style)FindResource("Servers.ContextMenu") };
    }

    private void OpenMenu(FrameworkElement target, Action<ItemsControl> fill)
    {
        var menu = NewMenu();
        fill(menu);
        if (menu.Items.Count == 0)
        {
            return;
        }
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private MenuItem Item(string header, PackIconKind? icon, Action action, string gesture = "", bool enabled = true, string? disabledTip = null)
    {
        var item = new MenuItem
        {
            Header = header,
            Style = (Style)FindResource("Servers.MenuItem"),
            InputGestureText = gesture,
            IsEnabled = enabled,
        };
        if (icon is { } kind)
        {
            item.Icon = new PackIcon { Kind = kind, Width = 16, Height = 16, Foreground = SvoRayPalette.TextSecondary };
        }
        if (!enabled && disabledTip is not null)
        {
            item.ToolTip = disabledTip;
            ToolTipService.SetShowOnDisabled(item, true);
        }
        item.Click += (_, e) =>
        {
            e.Handled = true;
            action();
        };
        return item;
    }

    private MenuItem Submenu(string header, PackIconKind icon, params object[] items)
    {
        var menu = new MenuItem
        {
            Header = header,
            Style = (Style)FindResource("Servers.MenuItem"),
            Icon = new PackIcon { Kind = icon, Width = 16, Height = 16, Foreground = SvoRayPalette.TextSecondary },
        };
        foreach (var item in items)
        {
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>A menu line that cannot be used here, with the reason in its tooltip.</summary>
    private static MenuItem Disabled(MenuItem item, string reason)
    {
        item.IsEnabled = false;
        item.ToolTip = reason;
        ToolTipService.SetShowOnDisabled(item, true);
        return item;
    }

    private MenuItem Caption(string text) => new()
    {
        Header = text,
        Style = (Style)FindResource("Servers.MenuCaption"),
    };

    private Separator Line() => new() { Style = (Style)FindResource("SvoRay.MenuSeparator") };

    private static bool Experts => SvoRayExpertMode.Current.IsOn;

    /// <summary>«Add»: clipboard, QR codes, a protocol by hand; for experts the complex kinds.</summary>
    private void FillAddMenu(ItemsControl menu)
    {
        menu.Items.Add(Item(ResUI.SvoRayAddFromClipboard, PackIconKind.ContentPaste, () => _ = AddFromClipboardAsync(), "Ctrl+V"));
        menu.Items.Add(Item(ResUI.SvoRayAddQrScreen, PackIconKind.QrcodeScan, () => _ = RunAsync(() => _main!.AddServerViaScanAsync())));
        menu.Items.Add(Item(ResUI.SvoRayAddQrImage, PackIconKind.ImageOutline, () => _ = RunAsync(() => _main!.AddServerViaImageAsync())));

        var manual = SvoRayServerRows.ManualProtocols
            .Select(type => (object)Item(SvoRayServerRows.ProtocolName(type), null, () => _ = AddAsync(type)))
            .ToArray();
        menu.Items.Add(Submenu(ResUI.SvoRayAddManually, PackIconKind.PencilPlusOutline, manual));

        if (Experts)
        {
            menu.Items.Add(Line());
            menu.Items.Add(Caption(ResUI.SvoRayExpertGroup));
            menu.Items.Add(Item(ResUI.SvoRayAddCustomConfig, PackIconKind.FileCodeOutline, () => _ = AddAsync(EConfigType.Custom)));
            menu.Items.Add(Item(ResUI.SvoRayAddCustomOutbound, PackIconKind.CodeJson, () => _ = AddAsync(EConfigType.Outbound)));
            menu.Items.Add(Item(ResUI.SvoRayAddPolicyGroup, PackIconKind.SourceMerge, () => _ = AddAsync(EConfigType.PolicyGroup)));
            menu.Items.Add(Item(ResUI.SvoRayAddProxyChain, PackIconKind.LinkVariant, () => _ = AddAsync(EConfigType.ProxyChain)));
        }
    }

    /// <summary>The menu of the whole list: select all, checks of every server, the clean-ups.</summary>
    private void FillListMenu(ItemsControl menu)
    {
        var listWide = !InStandaloneChip;
        var tip = ResUI.SvoRayServersListWideOnly;

        menu.Items.Add(Item(ResUI.menuSelectAll, PackIconKind.SelectAll, () => lstServers.SelectAll(), "Ctrl+A"));
        menu.Items.Add(Line());
        menu.Items.Add(Item(ResUI.SvoRayServersCheckAll, PackIconKind.SpeedometerMedium, () => _ = CheckAllAsync()));
        menu.Items.Add(Item(ResUI.SvoRayServersTestAllMixed, PackIconKind.Speedometer, () => _ = TestAllMixedAsync(), "Ctrl+E", listWide, tip));
        menu.Items.Add(Item(ResUI.SvoRayServersStopTest, PackIconKind.StopCircleOutline, () => _vm?.ServerSpeedtestStop(), "Esc"));
        menu.Items.Add(Line());
        menu.Items.Add(Item(ResUI.SvoRayServersSortByResult, PackIconKind.SortAscending, () => _ = RunAsync(() => _vm!.SortServer(nameof(EServerColName.DelayVal))), enabled: listWide, disabledTip: tip));
        // The column headers of v2rayN's table: the same column again sorts the other way.
        var columns = SvoRayServerRows.SortColumns(_config.GuiItem.EnableStatistics, _config.SpeedTestItem.IPAPIUrl.IsNotEmpty())
            .Select(column => (object)Item(column.Label, null, () => _ = RunAsync(() => _vm!.SortServer(column.Column.ToString()))))
            .ToArray();
        var sortBy = Submenu(ResUI.SvoRayServersSortBy, PackIconKind.Sort, columns);
        sortBy.ToolTip = ResUI.SvoRayServersSortByTip;
        menu.Items.Add(listWide ? sortBy : Disabled(sortBy, tip));
        menu.Items.Add(Item(ResUI.menuRemoveDuplicateServer, PackIconKind.ContentDuplicate, RemoveDuplicates, enabled: listWide, disabledTip: tip));
        menu.Items.Add(Item(ResUI.SvoRayServersRemoveInvalid, PackIconKind.DeleteSweepOutline, () => _ = RemoveInvalidAsync(), enabled: listWide, disabledTip: tip));
    }

    /// <summary>The menu of the selected servers (the row's "…", a right click, the selection bar).</summary>
    private void FillServerMenu(ItemsControl menu)
    {
        var count = lstServers.SelectedItems.Count;
        if (count == 0 || _vm is null)
        {
            return;
        }
        var one = count == 1;

        if (one)
        {
            menu.Items.Add(Item(ResUI.SvoRayServerDetails, PackIconKind.InformationOutline, ShowDetails));
            menu.Items.Add(Item(ResUI.SvoRayServerMakeActive, PackIconKind.CheckCircleOutline, () => _ = MakeActiveAsync(), "Enter"));
        }
        menu.Items.Add(Submenu(ResUI.SvoRayServerTests, PackIconKind.SpeedometerMedium,
            Item(ResUI.menuTcpingServer, null, () => _ = TestAsync(ESpeedActionType.Tcping), "Ctrl+O"),
            Item(ResUI.menuRealPingServer, null, () => _ = TestAsync(ESpeedActionType.Realping), "Ctrl+R"),
            Item(ResUI.menuUdpTestServer, null, () => _ = TestAsync(ESpeedActionType.UdpTest)),
            Item(ResUI.menuSpeedServer, null, () => _ = TestAsync(ESpeedActionType.Speedtest), "Ctrl+T")));
        menu.Items.Add(Line());
        if (one)
        {
            menu.Items.Add(Item(ResUI.SvoRayServerShare, PackIconKind.QrcodeEdit, () => _ = ShareAsync()));
        }
        menu.Items.Add(Item(ResUI.SvoRayServerCopyLink, PackIconKind.ContentCopy, () => _ = CopyLinkAsync(), "Ctrl+C"));
        if (one)
        {
            menu.Items.Add(Item(ResUI.SvoRayServerEdit, PackIconKind.PencilOutline, () => _ = EditSelectedAsync(), "Ctrl+D"));
        }
        menu.Items.Add(Item(ResUI.SvoRayServerClone, PackIconKind.ContentDuplicate, () => RunCommand(_vm.CopyServerCmd)));

        if (one)
        {
            var move = Submenu(ResUI.SvoRayServerMove, PackIconKind.SwapVertical,
                Item(ResUI.menuMoveTop, PackIconKind.ArrowCollapseUp, () => _ = MoveAsync(EMove.Top), "T"),
                Item(ResUI.menuMoveUp, PackIconKind.ArrowUp, () => _ = MoveAsync(EMove.Up), "U"),
                Item(ResUI.menuMoveDown, PackIconKind.ArrowDown, () => _ = MoveAsync(EMove.Down), "D"),
                Item(ResUI.menuMoveBottom, PackIconKind.ArrowCollapseDown, () => _ = MoveAsync(EMove.Bottom), "B"));
            // v2rayN moves within the whole list, and this chip hides the subscriptions' servers.
            menu.Items.Add(InStandaloneChip ? Disabled(move, ResUI.SvoRayServersListWideOnly) : move);
        }
        var groups = _vm.SubItems
            .Select(sub => (object)Item(
                sub.Id.IsNullOrEmpty() ? ResUI.SvoRayStandaloneServers : SvoRaySubscriptionLabel.For(sub),
                null,
                () => MoveToGroup(sub)))
            .ToArray();
        menu.Items.Add(Submenu(ResUI.SvoRayServerMoveToGroup, PackIconKind.FolderMoveOutline, groups));

        if (Experts)
        {
            menu.Items.Add(Line());
            menu.Items.Add(Caption(ResUI.SvoRayExpertGroup));
            menu.Items.Add(Submenu(ResUI.SvoRayServerExport, PackIconKind.Export,
                Item(ResUI.SvoRayExportConfigFile, null, () => RunCommand(_vm.Export2ClientConfigCmd), enabled: one),
                Item(ResUI.SvoRayExportConfigClipboard, null, () => RunCommand(_vm.Export2ClientConfigClipboardCmd), enabled: one),
                Item(ResUI.SvoRayExportBase64, null, () => _ = RunSelectedAsync(() => _vm.Export2ShareUrlAsync(true))),
                Item(ResUI.SvoRayExportInner, null, () => _ = RunSelectedAsync(() => _vm.Export2InnerUrlAsync()))));
            // ConfigHandler.AddGroupAllServer / AddGroupRegionServer build the group from one subscription.
            var genGroup = Submenu(ResUI.SvoRayServerGenGroup, PackIconKind.SourceMerge,
                Item(ResUI.menuAllServers, null, () => RunCommand(_vm.GenGroupAllServerCmd)),
                Item(ResUI.menuGenRegionGroup, null, () => RunCommand(_vm.GenGroupRegionServerCmd)));
            menu.Items.Add(_chip?.Kind == ESvoRayServerChipKind.Subscription
                ? genGroup
                : Disabled(genGroup, ResUI.SvoRayServersGenGroupNeedsSub));
        }

        menu.Items.Add(Line());
        var delete = Item(ResUI.SvoRayServerDelete, PackIconKind.TrashCanOutline, () => _ = DeleteAsync(), "Delete");
        delete.Foreground = SvoRayPalette.Danger;
        menu.Items.Add(delete);
    }

    #endregion Menus

    #region Actions

    /// <summary>Runs a v2rayN command on the selection, as its menu item in the classic table would.</summary>
    private void RunCommand<TParam>(ReactiveCommand<TParam, RxVoid> command, TParam parameter)
    {
        ICommand asCommand = command;
        if (asCommand.CanExecute(parameter))
        {
            asCommand.Execute(parameter);
        }
    }

    private void RunCommand(ReactiveCommand<RxVoid, RxVoid> command)
    {
        if (SyncSelection())
        {
            RunCommand(command, RxVoid.Default);
        }
    }

    private async Task RunSelectedAsync(Func<Task> action)
    {
        if (SyncSelection())
        {
            await RunAsync(action);
        }
    }

    /// <summary>A v2rayN call from a click: a failure is logged and said, never thrown into the dispatcher.</summary>
    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay servers page", ex);
            Shell?.ShowStatus(ResUI.OperationFailed, true);
        }
    }

    private Task MakeActiveAsync() => RunSelectedAsync(() => _vm!.SetDefaultServer());

    private Task TestAsync(ESpeedActionType type) => RunSelectedAsync(() => _vm!.ServerSpeedtest(type));

    private Task ShareAsync() => RunSelectedAsync(() => _vm!.ShareServerAsync());

    /// <summary>Copies the share links; v2rayN only writes that to its log, so the page says it.</summary>
    private async Task CopyLinkAsync()
    {
        // Groups and custom configs have no share link.
        var links = SelectedRows().Count(row => !row.ConfigType.IsComplexType());
        await RunSelectedAsync(() => _vm!.Export2ShareUrlAsync(false));
        if (links > 0)
        {
            Shell?.ShowStatus(links == 1 ? ResUI.SvoRayLinkCopied : string.Format(ResUI.SvoRayLinksCopied, links), false);
        }
    }

    private Task MoveAsync(EMove move)
    {
        if (InStandaloneChip)
        {
            Shell?.ShowNotice(ResUI.SvoRayServersListWideOnly, ESvoRayNoticeKind.Warning);
            return Task.CompletedTask;
        }
        return RunSelectedAsync(() => _vm!.MoveServer(move));
    }

    private void MoveToGroup(SubItem sub)
    {
        if (SyncSelection(keep: false))
        {
            RunCommand(_vm!.MoveToGroupCmd, sub);
        }
    }

    /// <summary>«Check all»: the real delay of every server in the list, v2rayN's "fast real ping".</summary>
    private async Task CheckAllAsync()
    {
        if (_vm is null || _view is null || _view.IsEmpty)
        {
            return;
        }
        if (!InStandaloneChip)
        {
            await RunAsync(() => _vm.ServerSpeedtest(ESpeedActionType.FastRealping));
            return;
        }
        // v2rayN would test every server; here only the standalone ones the list shows.
        _vm.SelectedProfiles = _view.Cast<ProfileItemModel>().ToList();
        await RunAsync(() => _vm.ServerSpeedtest(ESpeedActionType.Realping));
    }

    private async Task TestAllMixedAsync()
    {
        if (_vm is null || InStandaloneChip)
        {
            return;
        }
        await RunAsync(() => _vm.ServerSpeedtest(ESpeedActionType.Mixedtest));
    }

    private async Task DeleteAsync()
    {
        var rows = SelectedRows();
        if (rows.Count == 0 || _vm is null)
        {
            return;
        }
        _pendingQuestion = rows.Count == 1
            ? string.Format(ResUI.SvoRayServerDeleteOne, SvoRayServerRows.NameOf(rows[0]).Name)
            : string.Format(ResUI.SvoRayServerDeleteMany, rows.Count);
        try
        {
            if (SyncSelection(keep: false))
            {
                await RunAsync(() => _vm.RemoveServerAsync());
            }
        }
        finally
        {
            _pendingQuestion = null;
        }
    }

    private void RemoveDuplicates()
    {
        if (_vm is null || InStandaloneChip)
        {
            return;
        }
        _pendingQuestion = ResUI.SvoRayServerRemoveQuestion;
        try
        {
            RunCommand(_vm.RemoveDuplicateServerCmd, RxVoid.Default);
        }
        finally
        {
            // The question is asked synchronously at the start of the command, or not at all.
            _pendingQuestion = null;
        }
    }

    /// <summary>v2rayN removes these without asking; SvoRay asks first.</summary>
    private async Task RemoveInvalidAsync()
    {
        if (_vm is null || InStandaloneChip || !Confirm(ResUI.SvoRayServerRemoveQuestion))
        {
            return;
        }
        await RunAsync(() => _vm.RemoveInvalidServerResult());
    }

    private async Task AddFromClipboardAsync()
    {
        if (_main is not null)
        {
            await RunAsync(() => _main.AddServerViaClipboardAsync(null));
        }
    }

    /// <summary>
    /// «Add → Manually» and the kinds for experts: a new server of that kind in the current
    /// subscription (v2rayN's rule), edited in the side panel; a group in its v2rayN window.
    /// </summary>
    private async Task AddAsync(EConfigType type)
    {
        if (_main is null)
        {
            return;
        }
        if (SvoRayServerRows.EditorFor(type) == ESvoRayServerEditor.Group)
        {
            await RunAsync(() => _main.AddServerAsync(type));
            return;
        }
        var item = new ProfileItem
        {
            Subid = _config.SubIndexId,
            ConfigType = type,
            IsSub = false,
        };
        OpenEditor(item, isNew: true);
    }

    private async Task EditSelectedAsync()
    {
        if (_vm is null || PrimaryRow() is not { } row)
        {
            return;
        }
        var item = await AppManager.Instance.GetProfileItem(row.IndexId);
        if (item is null)
        {
            Shell?.ShowStatus(ResUI.PleaseSelectServer, true);
            return;
        }
        if (SvoRayServerRows.EditorFor(item.ConfigType) == ESvoRayServerEditor.Group)
        {
            lstServers.SelectedItem = row;
            await RunSelectedAsync(() => _vm.EditServerAsync());
            return;
        }
        OpenEditor(item, isNew: false);
    }

    private void OpenEditor(ProfileItem item, bool isNew)
    {
        if (Shell is null || _vm is null)
        {
            return;
        }

        var title = isNew
            ? string.Format(ResUI.SvoRayNewServerTitle, SvoRayServerRows.ProtocolName(item.ConfigType))
            : ResUI.SvoRayEditServerTitle;
        if (SvoRayServerRows.EditorFor(item.ConfigType) == ESvoRayServerEditor.Custom)
        {
            var custom = new AddServer2ViewModel(item);
            var editor = new CustomServerEditor(custom);
            editor.Saved += (_, _) => AfterSave(custom.SelectedSource.IndexId, isNew);
            editor.Cancelled += (_, _) => Shell.CloseEditor();
            Shell.ShowEditor(title, editor, () =>
            {
                // A file picked with "Browse" is already imported, saved or not.
                if (custom.IsModified)
                {
                    _ = _vm.RefreshServers();
                }
            }, () => !editor.HasEdits || ConfirmDiscard());
            return;
        }

        var standard = new AddServerViewModel(item);
        var serverEditor = new ServerEditor(standard);
        serverEditor.Saved += (_, _) => AfterSave(standard.SelectedSource.IndexId, isNew);
        serverEditor.Cancelled += (_, _) => Shell.CloseEditor();
        Shell.ShowEditor(title, serverEditor, canClose: () => !serverEditor.HasEdits || ConfirmDiscard());
    }

    /// <summary>
    /// What v2rayN does once its editor window says "saved": ProfilesViewModel.EditServerAsync for
    /// an edited server, MainWindowViewModel.AddServerAsync for a new one.
    /// </summary>
    private void AfterSave(string? indexId, bool isNew)
    {
        Shell?.CloseEditor();
        if (_vm is null)
        {
            return;
        }
        _keepSelection = indexId.IsNotEmpty() ? [indexId!] : null;
        if (isNew)
        {
            // The first server becomes the default only in the refresh; AfterRefresh checks then.
            _reloadIfDefault = indexId;
            _ = _vm.RefreshServers();
            return;
        }
        _ = _vm.RefreshServers();
        if (indexId.IsNotEmpty() && indexId == _config.IndexId)
        {
            // The server in use changed: the core restarts with it, as after v2rayN's editor.
            _vm.ReloadRequested.Publish();
        }
    }

    private bool Confirm(string question) => Confirm(question, ResUI.SvoRayRemove);

    private bool Confirm(string question, string confirm)
    {
        var owner = Window.GetWindow(this);
        return owner is not null && SvoRayConfirmWindow.Ask(owner, question, confirm);
    }

    /// <summary>Asked before an editor with changes is closed by Esc, a click beside it or another section.</summary>
    private bool ConfirmDiscard() => Confirm(ResUI.SvoRayEditorDiscardQuestion, ResUI.SvoRayEditorDiscard);

    #endregion Actions

    #region Side panels

    /// <summary>
    /// The server's side panel: what v2rayN's table had as columns (address, port, transport,
    /// TLS, subscription, IP, traffic), the last results, and the main actions.
    /// </summary>
    private void ShowDetails()
    {
        if (Shell is null || PrimaryRow() is not { } row)
        {
            return;
        }

        var rows = SvoRayServerRows.Details(row, _rowText.SourceLabelOf(row),
            _config.GuiItem.EnableStatistics, _config.SpeedTestItem.IPAPIUrl.IsNotEmpty());
        var (_, delayText) = SvoRayServerRows.Delay(row.Delay, row.DelayVal, ResUI.SvoRayMilliseconds, ResUI.SvoRayDelayFailed);
        if (delayText.IsNotEmpty())
        {
            rows.Insert(0, (ResUI.SvoRayServerDelay, delayText));
        }
        var speed = SvoRayServerRows.Speed(row.SpeedVal, ResUI.SvoRaySpeedMegabytes);
        if (speed.IsNotEmpty())
        {
            rows.Insert(delayText.IsNotEmpty() ? 1 : 0, (ResUI.SvoRayServerSpeed, speed));
        }

        var list = new StackPanel();
        foreach (var (label, value) in rows)
        {
            list.Children.Add(new HeaderedContentControl
            {
                Style = (Style)FindResource("SvoRay.SettingValue"),
                Header = label,
                Content = new TextBlock
                {
                    Text = value,
                    MaxWidth = 210,
                    TextAlignment = TextAlignment.Right,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = SvoRayPalette.TextSecondary,
                    ToolTip = value,
                },
            });
        }

        var column = new StackPanel { Margin = new Thickness(18, 4, 18, 18) };
        var title = new TextBlock
        {
            Text = SvoRayServerRows.NameOf(row).Name,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        };
        SvoRayTextScale.Apply(title, 14);
        column.Children.Add(title);
        column.Children.Add(new HeaderedContentControl
        {
            Style = (Style)FindResource("SvoRay.SettingGroup"),
            Content = list,
        });

        var actions = new WrapPanel { Margin = new Thickness(-4, 0, 0, 0) };
        if (!row.IsActive)
        {
            actions.Children.Add(PanelButton(ResUI.SvoRayServerMakeActive, PackIconKind.CheckCircleOutline, () =>
            {
                Shell.CloseEditor();
                _ = SelectAndRun(row, MakeActiveAsync);
            }));
        }
        actions.Children.Add(PanelButton(ResUI.SvoRayServerEdit, PackIconKind.PencilOutline, () => _ = SelectAndRun(row, EditSelectedAsync)));
        actions.Children.Add(PanelButton(ResUI.SvoRayServerShare, PackIconKind.QrcodeEdit, () => _ = SelectAndRun(row, ShareAsync)));
        actions.Children.Add(PanelButton(ResUI.menuRealPingServer, PackIconKind.SpeedometerMedium, () =>
        {
            Shell.CloseEditor();
            _ = SelectAndRun(row, () => TestAsync(ESpeedActionType.Realping));
        }));
        column.Children.Add(actions);

        Shell.ShowEditor(ResUI.SvoRayServerDetails, new ScrollViewer
        {
            Content = column,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });
    }

    /// <summary>
    /// An action of the details panel, on that server: a refresh since the panel opened has put
    /// new row objects in the list, so the row is found again by its id. Gone means nothing to do.
    /// </summary>
    private async Task SelectAndRun(ProfileItemModel row, Func<Task> action)
    {
        var current = _view?.Cast<ProfileItemModel>().FirstOrDefault(item => item.IndexId == row.IndexId);
        if (current is null)
        {
            Shell?.ShowStatus(ResUI.PleaseSelectServer, true);
            return;
        }
        lstServers.SelectedItems.Clear();
        lstServers.SelectedItem = current;
        await action();
    }

    private Button PanelButton(string text, PackIconKind icon, Action action)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new PackIcon { Kind = icon, Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button
        {
            Content = content,
            Style = (Style)FindResource("SvoRay.GhostButton"),
            Foreground = SvoRayPalette.Accent,
            Height = 34,
            Margin = new Thickness(0, 0, 4, 4),
        };
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>The share panel: the QR code on white, the link, a copy button.</summary>
    private void ShowShare(string url)
    {
        if (Shell is null)
        {
            return;
        }

        var column = new StackPanel { Margin = new Thickness(18, 4, 18, 18) };
        column.Children.Add(new Border
        {
            Width = 248,
            Height = 248,
            Padding = new Thickness(12),
            Margin = new Thickness(0, 4, 0, 14),
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brushes.White,
            CornerRadius = new CornerRadius(12),
            Child = new Image
            {
                Source = QRCodeWindowsUtils.GetQRCode(url),
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true,
            },
        });
        column.Children.Add(new TextBlock
        {
            Text = ResUI.SvoRayShareHint,
            Style = (Style)FindResource("SvoRay.Caption"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });
        var link = new TextBox
        {
            Text = url,
            IsReadOnly = true,
            Style = (Style)FindResource("Editor.MultiLine"),
            TextWrapping = TextWrapping.Wrap,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 140,
        };
        column.Children.Add(link);
        var copy = PanelButton(ResUI.SvoRayServerCopyLink, PackIconKind.ContentCopy, () =>
        {
            WindowsUtils.SetClipboardData(url);
            Shell.ShowStatus(ResUI.SvoRayLinkCopied, false);
        });
        copy.Margin = new Thickness(-4, 8, 0, 0);
        copy.HorizontalAlignment = HorizontalAlignment.Left;
        column.Children.Add(copy);

        Shell.ShowEditor(ResUI.SvoRayShareTitle, new ScrollViewer
        {
            Content = column,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });
    }

    #endregion Side panels

    #region Drag and drop

    // As in v2rayN's table, only with "Allow drag and drop to sort" (UiItem.EnableDragDropSort) on.

    private void LstServers_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragItem = FindAncestor<ButtonBase>(e.OriginalSource as DependencyObject) is null
            ? (FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject))?.DataContext as ProfileItemModel
            : null;
    }

    private void LstServers_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragItem is null || InStandaloneChip)
        {
            return;
        }
        var diff = _dragStart - e.GetPosition(null);
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }
        var item = _dragItem;
        _dragItem = null;
        DragDrop.DoDragDrop(lstServers, new DataObject(typeof(ProfileItemModel), item), DragDropEffects.Move);
    }

    private void LstServers_Drop(object sender, DragEventArgs e)
    {
        if (_vm is null
            || e.Data.GetData(typeof(ProfileItemModel)) is not ProfileItemModel dragged
            || FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is not ProfileItemModel target)
        {
            return;
        }
        var from = _vm.ProfileItems.IndexOf(dragged);
        _keepSelection = [dragged.IndexId];
        _ = RunAsync(() => _vm.MoveServerTo(from, target));
    }

    #endregion Drag and drop

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }
}
