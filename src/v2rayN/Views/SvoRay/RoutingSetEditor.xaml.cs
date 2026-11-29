using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// One v2rayN rule set in the side panel: its options and its ordered rules, on v2rayN's own
/// RoutingRuleSettingViewModel (in place of RoutingRuleSettingWindow). The rules are edited in
/// memory and stored with the set on Save, as in v2rayN; a rule itself opens in the side panel
/// through the view model's own edit dialog (see SvoRayPanelDialogs).
/// </summary>
/// <remarks>
/// SvoRay's own set opens read-only: shown, its rules exported, the set copied, nothing changed.
/// </remarks>
public partial class RoutingSetEditor : UserControl
{
    private readonly RoutingRuleSettingViewModel _vm;
    private readonly bool _readOnly;
    private readonly Func<RoutingRuleDetailsViewModel, Task<bool>> _editRule;
    private bool _loading = true;
    private bool _closed;

    /// <summary>What the view model's yes/no questions get: the editor asked already.</summary>
    private bool _confirmed;

    private bool _importAppend;

    /// <param name="editRule">Shows one rule; true when the user confirmed it and the view model may take it.</param>
    public RoutingSetEditor(RoutingRuleSettingViewModel vm, bool readOnly, Func<RoutingRuleDetailsViewModel, Task<bool>> editRule)
    {
        InitializeComponent();
        _vm = vm;
        _readOnly = readOnly;
        _editRule = editRule;

        _vm.RequestClose += (_, _) => _closed = true;
        _vm.ShowYesNoInteraction.RegisterHandler(interaction =>
            interaction.SetOutput(interaction.Input == ResUI.AddBatchRoutingRulesYesNo ? _importAppend : _confirmed));
        _vm.SetClipboardDataInteraction.RegisterHandler(interaction =>
        {
            WindowsUtils.SetClipboardData(interaction.Input);
            interaction.SetOutput(RxVoid.Default);
        });
        _vm.ReadTextFromClipboardInteraction.RegisterHandler(interaction =>
            interaction.SetOutput(WindowsUtils.GetClipboardData()));
        _vm.BrowseRulesFileInteraction.RegisterHandler(interaction =>
            interaction.SetOutput(UI.OpenFileDialog(out var fileName, "Rules|*.json|All|*.*") == true ? fileName : null));

        cmbDomainStrategy.ItemsSource = Global.DomainStrategies.AppendEmpty();
        cmbDomainStrategy4Singbox.ItemsSource = Global.DomainStrategies4Sbox;

        var item = _vm.SelectedRouting;
        txtRemarks.Text = item.Remarks;
        txtSort.Text = item.Sort.ToString(CultureInfo.InvariantCulture);
        cmbDomainStrategy.SelectedItem = item.DomainStrategy ?? string.Empty;
        cmbDomainStrategy4Singbox.SelectedItem = item.DomainStrategy4Singbox ?? string.Empty;
        txtUrl.Text = item.Url;
        txtCustomIcon.Text = item.CustomIcon;
        txtCustomRuleset.Text = item.CustomRulesetPath4Singbox;

        foreach (var box in new[] { txtRemarks, txtSort, txtUrl, txtCustomIcon, txtCustomRuleset })
        {
            box.TextChanged += (_, _) => MarkChanged();
        }
        cmbDomainStrategy.SelectionChanged += (_, _) => MarkChanged();
        cmbDomainStrategy4Singbox.SelectionChanged += (_, _) => MarkChanged();

        btnBrowseCustomIcon.Click += (_, _) => Browse(txtCustomIcon, "PNG,ICO|*.png;*.ico");
        btnBrowseRuleset.Click += (_, _) => Browse(txtCustomRuleset, "Config|*.json|All|*.*");
        btnRulesetExample.Click += (_, _) =>
            ProcUtils.ProcessStart("https://github.com/2dust/v2rayCustomRoutingList/blob/master/singbox_custom_ruleset_example.json");
        btnAddRule.Click += async (_, _) => await AddRuleAsync();
        btnImport.Click += (_, _) => ShowImportMenu();
        lstRules.MouseDoubleClick += async (_, e) =>
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is RoutingRuleRow row)
            {
                await EditRuleAsync(row);
            }
        };
        lstRules.KeyDown += LstRules_KeyDown;

        if (_readOnly)
        {
            bdAutomatic.Visibility = Visibility.Visible;
            pnlFields.IsEnabled = false;
            pnlRuleActions.Visibility = Visibility.Collapsed;
            txtRulesTip.Text = ResUI.SvoRayRoutingRulesReadOnlyTip;
            btnSave.Content = ResUI.SvoRayRoutingSetCopy;
            btnCancel.Content = ResUI.SvoRayCloseEditor;
            btnSave.Click += (_, _) => CopyRequested?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            btnSave.Click += async (_, _) => await SaveAsync();
        }
        btnCancel.Click += (_, _) => Cancelled?.Invoke(this, EventArgs.Empty);

        RoutingUi.ForwardWheel(lstRules, EditorScroll);

        ShowRules();
        _loading = false;
    }

    /// <summary>The set was stored.</summary>
    public event EventHandler? Saved;

    public event EventHandler? Cancelled;

    /// <summary>The read-only set is to be copied into one the user can edit.</summary>
    public event EventHandler? CopyRequested;

    /// <summary>Edits not stored yet.</summary>
    public bool HasChanges { get; private set; }

    private void MarkChanged()
    {
        if (!_loading && !_readOnly)
        {
            HasChanges = true;
        }
    }

    private void Browse(TextBox target, string filter)
    {
        if (UI.OpenFileDialog(out var fileName, filter) == true)
        {
            target.Text = fileName;
        }
    }

    #region Rules

    private void ShowRules(IReadOnlyCollection<string>? select = null)
    {
        var selectedIds = select ?? SelectedRows().Select(row => row.Model.Id).ToList();
        var rows = _vm.RulesItems.Select(model => new RoutingRuleRow(model, !_readOnly)).ToList();
        lstRules.ItemsSource = rows;
        foreach (var row in rows.Where(row => selectedIds.Contains(row.Model.Id)))
        {
            lstRules.SelectedItems.Add(row);
        }

        txtRulesCaption.Text = string.Format(ResUI.SvoRayRoutingRulesCaption, rows.Count);
        txtNoRules.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        lstRules.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private List<RoutingRuleRow> SelectedRows() => lstRules.SelectedItems.Cast<RoutingRuleRow>().ToList();

    /// <summary>The rows an action applies to: the selection when the row is in it, else the row alone.</summary>
    private List<RoutingRuleRow> Targets(RoutingRuleRow? row)
    {
        var selected = SelectedRows();
        return row is null || selected.Contains(row) ? selected : [row];
    }

    /// <summary>Points the view model at the rows its next command acts on.</summary>
    private bool Prepare(IReadOnlyList<RoutingRuleRow> rows)
    {
        if (rows.Count == 0)
        {
            return false;
        }
        _vm.SelectedSource = rows[0].Model;
        _vm.SelectedSources = rows.Select(row => (RulesItemModel)row.Model).ToList();
        return true;
    }

    private string Signature() => string.Join(",", _vm.RulesItems.Select(rule => rule.Id));

    private async Task AddRuleAsync()
    {
        if (await RunRuleEditAsync(blNew: true))
        {
            MarkChanged();
            ShowRules(select: [_vm.RulesItems.FirstOrDefault()?.Id ?? string.Empty]);
        }
    }

    private async Task EditRuleAsync(RoutingRuleRow row)
    {
        if (_readOnly || !Prepare([row]))
        {
            return;
        }
        if (await RunRuleEditAsync(blNew: false))
        {
            MarkChanged();
            ShowRules(select: [row.Model.Id]);
        }
    }

    /// <summary>
    /// The view model's own add/edit: it builds the rule's view model, asks its dialog - here the
    /// rule editor in the side panel - and on true takes the rule into the set.
    /// </summary>
    private async Task<bool> RunRuleEditAsync(bool blNew)
    {
        var taken = false;
        Task edit;
        using (SvoRayPanelDialogs.Route(dialog => dialog is RoutingRuleDetailsViewModel rule ? Track(rule) : null))
        {
            edit = _vm.RuleEditAsync(blNew);
        }
        await edit;
        return taken;

        async Task<bool> Track(RoutingRuleDetailsViewModel rule)
        {
            var result = await _editRule(rule);
            taken |= result;
            return result;
        }
    }

    /// <summary>
    /// The set's own rule behind a row (the rows are copies). The view model hands it to its edit
    /// dialog only, so the dialog is answered at once, without showing anything.
    /// </summary>
    private RulesItem? FindRule(RoutingRuleRow row)
    {
        RulesItem? found = null;
        _vm.SelectedSource = row.Model;
        using (SvoRayPanelDialogs.Route(dialog =>
        {
            if (dialog is not RoutingRuleDetailsViewModel rule)
            {
                return null;
            }
            found = rule.SelectedSource;
            return Task.FromResult(false);
        }))
        {
            _ = _vm.RuleEditAsync(false);
        }
        return found;
    }

    private void TogRuleEnabled_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { DataContext: RoutingRuleRow row } toggle || _readOnly)
        {
            return;
        }
        var enabled = toggle.IsChecked == true;
        foreach (var target in Targets(row))
        {
            if (FindRule(target) is { } rule)
            {
                rule.Enabled = enabled;
            }
        }
        _vm.RefreshRulesItems();
        MarkChanged();
        ShowRules();
    }

    private void BtnRuleMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RoutingRuleRow row } button)
        {
            return;
        }
        if (!SelectedRows().Contains(row))
        {
            lstRules.SelectedItems.Clear();
            lstRules.SelectedItems.Add(row);
        }

        var menu = RoutingUi.Menu(button);
        var targets = Targets(row);
        if (!_readOnly)
        {
            RoutingUi.Item(menu, ResUI.SvoRayRoutingSetEdit, async () => await EditRuleAsync(row), targets.Count == 1);
            RoutingUi.Separator(menu);
            RoutingUi.Item(menu, ResUI.menuMoveTop, async () => await MoveAsync(row, EMove.Top), targets.Count == 1);
            RoutingUi.Item(menu, ResUI.menuMoveUp, async () => await MoveAsync(row, EMove.Up), targets.Count == 1);
            RoutingUi.Item(menu, ResUI.menuMoveDown, async () => await MoveAsync(row, EMove.Down), targets.Count == 1);
            RoutingUi.Item(menu, ResUI.menuMoveBottom, async () => await MoveAsync(row, EMove.Bottom), targets.Count == 1);
            RoutingUi.Separator(menu);
        }
        RoutingUi.Item(menu, ResUI.menuRuleExportSelected, async () => await ExportAsync(targets));
        if (!_readOnly)
        {
            RoutingUi.Item(menu, ResUI.menuRuleRemove, async () => await RemoveAsync(targets));
        }
        menu.IsOpen = true;
    }

    private async Task MoveAsync(RoutingRuleRow row, EMove move)
    {
        if (_readOnly || !Prepare([row]))
        {
            return;
        }
        await _vm.MoveRule(move);
        MarkChanged();
        ShowRules(select: [row.Model.Id]);
    }

    private async Task ExportAsync(IReadOnlyList<RoutingRuleRow> rows)
    {
        if (!Prepare(rows))
        {
            return;
        }
        await _vm.RuleExportSelectedAsync();
        ShowStatus(string.Format(ResUI.SvoRayRoutingRulesExported, rows.Count), false);
    }

    private async Task RemoveAsync(IReadOnlyList<RoutingRuleRow> rows)
    {
        if (_readOnly || rows.Count == 0)
        {
            return;
        }
        var question = rows.Count == 1
            ? string.Format(ResUI.SvoRayRoutingRuleRemoveQuestion, rows[0].Title)
            : string.Format(ResUI.SvoRayRoutingRulesRemoveQuestion, rows.Count);
        if (!SvoRayConfirmWindow.Ask(Window.GetWindow(this)!, question, ResUI.SvoRayRemove) || !Prepare(rows))
        {
            return;
        }

        _confirmed = true;
        try
        {
            await _vm.RuleRemoveAsync();
        }
        finally
        {
            _confirmed = false;
        }
        MarkChanged();
        ShowRules(select: []);
    }

    private async void LstRules_KeyDown(object sender, KeyEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count == 0)
        {
            return;
        }
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        switch (e.Key)
        {
            case Key.C when ctrl:
                e.Handled = true;
                await ExportAsync(rows);
                break;
            case Key.Enter when !ctrl:
                e.Handled = true;
                await EditRuleAsync(rows[0]);
                break;
            case Key.Delete or Key.Back when !ctrl:
                e.Handled = true;
                await RemoveAsync(rows);
                break;
            // v2rayN's keys: top, up, down, bottom.
            case Key.T when !ctrl && rows.Count == 1:
                e.Handled = true;
                await MoveAsync(rows[0], EMove.Top);
                break;
            case Key.U when !ctrl && rows.Count == 1:
                e.Handled = true;
                await MoveAsync(rows[0], EMove.Up);
                break;
            case Key.D when !ctrl && rows.Count == 1:
                e.Handled = true;
                await MoveAsync(rows[0], EMove.Down);
                break;
            case Key.B when !ctrl && rows.Count == 1:
                e.Handled = true;
                await MoveAsync(rows[0], EMove.Bottom);
                break;
        }
    }

    #endregion Rules

    #region Import

    private void ShowImportMenu()
    {
        var menu = RoutingUi.Menu(btnImport);
        RoutingUi.Caption(menu, ResUI.SvoRayRoutingImportAppend);
        RoutingUi.Item(menu, ResUI.menuImportRulesFromFile, async () => await ImportAsync(ERuleSource.File, append: true));
        RoutingUi.Item(menu, ResUI.menuImportRulesFromClipboard, async () => await ImportAsync(ERuleSource.Clipboard, append: true));
        RoutingUi.Item(menu, ResUI.menuImportRulesFromUrl, async () => await ImportAsync(ERuleSource.Url, append: true));
        RoutingUi.Separator(menu);
        RoutingUi.Caption(menu, ResUI.SvoRayRoutingImportReplace);
        RoutingUi.Item(menu, ResUI.menuImportRulesFromFile, async () => await ImportAsync(ERuleSource.File, append: false));
        RoutingUi.Item(menu, ResUI.menuImportRulesFromClipboard, async () => await ImportAsync(ERuleSource.Clipboard, append: false));
        RoutingUi.Item(menu, ResUI.menuImportRulesFromUrl, async () => await ImportAsync(ERuleSource.Url, append: false));
        menu.IsOpen = true;
    }

    private enum ERuleSource
    {
        File,
        Clipboard,
        Url
    }

    /// <summary>
    /// The view model's own import. It asks whether to add to the rules or replace them; the menu
    /// item the user picked has answered that already.
    /// </summary>
    private async Task ImportAsync(ERuleSource source, bool append)
    {
        var before = Signature();
        _importAppend = append;
        switch (source)
        {
            case ERuleSource.File:
                if (UI.OpenFileDialog(out var fileName, "Rules|*.json|All|*.*") != true)
                {
                    return;
                }
                await _vm.ImportRulesFromFileAsync(fileName);
                break;
            case ERuleSource.Clipboard:
                await _vm.ImportRulesFromClipboardAsync(null);
                break;
            default:
                _vm.SelectedRouting.Url = txtUrl.Text.TrimEx();
                if (_vm.SelectedRouting.Url.IsNullOrEmpty())
                {
                    ShowStatus(ResUI.MsgNeedUrl, true);
                    txtUrl.Focus();
                    return;
                }
                ShowStatus(ResUI.SvoRayRoutingDownloadingRules, false);
                await _vm.ImportRulesFromUrlCmd.Execute().ToTask();
                break;
        }

        if (Signature() == before)
        {
            ShowStatus(ResUI.SvoRayRoutingImportFailed, true);
            return;
        }
        MarkChanged();
        ShowRules(select: []);
        ShowStatus(string.Format(ResUI.SvoRayRoutingImported, _vm.RulesItems.Count), false);
    }

    #endregion Import

    private async Task SaveAsync()
    {
        var remarks = txtRemarks.Text.TrimEx();
        if (remarks.IsNullOrEmpty())
        {
            ShowStatus(ResUI.PleaseFillRemarks, true);
            txtRemarks.Focus();
            return;
        }
        if (SvoRayRoutingSets.IsReservedName(remarks))
        {
            ShowStatus(ResUI.SvoRayRoutingReservedName, true);
            txtRemarks.Focus();
            return;
        }
        if (!int.TryParse(txtSort.Text.TrimEx(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sort))
        {
            ShowStatus(ResUI.SvoRayRoutingSortInvalid, true);
            txtSort.Focus();
            return;
        }

        var item = _vm.SelectedRouting;
        item.Remarks = remarks;
        item.Sort = sort;
        item.DomainStrategy = cmbDomainStrategy.SelectedItem as string ?? string.Empty;
        item.DomainStrategy4Singbox = cmbDomainStrategy4Singbox.SelectedItem as string ?? string.Empty;
        item.Url = txtUrl.Text.TrimEx();
        item.CustomIcon = txtCustomIcon.Text.TrimEx();
        item.CustomRulesetPath4Singbox = txtCustomRuleset.Text.TrimEx();

        btnSave.IsEnabled = false;
        try
        {
            _closed = false;
            await _vm.SaveCmd.Execute().ToTask();
        }
        finally
        {
            btnSave.IsEnabled = true;
        }
        if (!_closed)
        {
            ShowStatus(ResUI.OperationFailed, true);
            return;
        }
        HasChanges = false;
        Saved?.Invoke(this, EventArgs.Empty);
    }

    private void ShowStatus(string message, bool isError)
    {
        txtStatus.Text = message;
        txtStatus.Foreground = isError ? SvoRayPalette.Danger : SvoRayPalette.TextSecondary;
        txtStatus.Visibility = Visibility.Visible;
    }
}

/// <summary>One rule as the set editor lists it.</summary>
public sealed class RoutingRuleRow(RulesItemModel model, bool canEdit)
{
    public RulesItemModel Model { get; } = model;

    public bool CanEdit { get; } = canEdit;

    public bool Enabled => Model.Enabled;

    public string Title => Model.Remarks.IsNotEmpty()
        ? Model.Remarks!
        : Model.Domains.IsNotEmpty() ? Model.Domains : ResUI.SvoRayRoutingRuleUnnamed;

    /// <summary>Where the matched traffic goes, then what it is matched on.</summary>
    public string Detail
    {
        get
        {
            var parts = new List<string> { "→ " + (Model.OutboundTag.IsNullOrEmpty() ? "?" : Model.OutboundTag) };
            if (Model.RuleTypeName.IsNotEmpty())
            {
                parts.Add(Model.RuleTypeName);
            }
            if (Model.Port.IsNotEmpty())
            {
                parts.Add("port " + Model.Port);
            }
            if (Model.Network.IsNotEmpty())
            {
                parts.Add(Model.Network!);
            }
            if (Model.Protocols.IsNotEmpty())
            {
                parts.Add(Model.Protocols);
            }
            if (Model.InboundTags.IsNotEmpty())
            {
                parts.Add(Model.InboundTags);
            }
            if (Model.Remarks.IsNotEmpty() && Model.Domains.IsNotEmpty())
            {
                parts.Add(Model.Domains);
            }
            return string.Join(" · ", parts);
        }
    }
}
