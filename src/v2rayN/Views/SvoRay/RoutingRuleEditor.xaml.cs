using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// One routing rule in the side panel, on v2rayN's own RoutingRuleDetailsViewModel (in place of
/// RoutingRuleDetailsWindow). The fields go into the view model and its Save checks and writes
/// the rule; the outbound is typed or picked from a searchable list of the built-in tags and the
/// profiles (in place of ProfilesSelectWindow).
/// </summary>
public partial class RoutingRuleEditor : UserControl
{
    private readonly RoutingRuleDetailsViewModel _vm;
    private readonly List<ToggleButton> _protocols = [];
    private readonly List<ToggleButton> _inboundTags = [];
    private List<ProfileItemModel>? _profiles;
    private bool _closed;

    public RoutingRuleEditor(RoutingRuleDetailsViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        _vm.RequestClose += (_, _) => _closed = true;

        cmbRuleType.ItemsSource = Utils.GetEnumNames<ERuleType>().AppendEmpty();
        cmbNetwork.ItemsSource = Global.RuleNetworks;

        var rule = _vm.SelectedSource;
        txtRemarks.Text = _vm.Remarks;
        togEnabled.IsChecked = _vm.Enabled;
        togAutoSort.IsChecked = _vm.AutoSort;
        cmbRuleType.SelectedItem = _vm.RuleType ?? string.Empty;
        txtOutbound.Text = _vm.OutboundTag;
        txtPort.Text = _vm.Port;
        cmbNetwork.SelectedItem = _vm.Network ?? string.Empty;
        txtDomain.Text = _vm.Domain;
        txtIP.Text = _vm.IP;
        txtProcess.Text = _vm.Process;
        AddChips(pnlProtocols, _protocols, Global.RuleProtocols, rule.Protocol);
        AddChips(pnlInboundTags, _inboundTags, Global.InboundTags, rule.InboundTag);

        // Wired after the values are in, so loading them is not an edit.
        foreach (var box in new[] { txtRemarks, txtOutbound, txtPort, txtDomain, txtIP, txtProcess })
        {
            box.TextChanged += (_, _) => HasChanges = true;
        }
        cmbRuleType.SelectionChanged += (_, _) => HasChanges = true;
        cmbNetwork.SelectionChanged += (_, _) => HasChanges = true;
        foreach (var toggle in _protocols.Concat(_inboundTags).Append(togEnabled).Append(togAutoSort))
        {
            toggle.Click += (_, _) => HasChanges = true;
        }

        togPicker.Click += async (_, _) => await TogglePickerAsync();
        txtPickerSearch.TextChanged += (_, _) => ShowChoices();
        txtPickerSearch.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && lstPicker.Items.Count > 0)
            {
                e.Handled = true;
                lstPicker.SelectedIndex = 0;
                (lstPicker.ItemContainerGenerator.ContainerFromIndex(0) as UIElement)?.Focus();
            }
            else if (e.Key == Key.Enter && lstPicker.Items.Count > 0)
            {
                e.Handled = true;
                Pick((RoutingOutboundRow)lstPicker.Items[0]);
            }
        };
        lstPicker.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is RoutingOutboundRow row)
            {
                Pick(row);
            }
        };
        lstPicker.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && lstPicker.SelectedItem is RoutingOutboundRow row)
            {
                e.Handled = true;
                Pick(row);
            }
        };
        btnDoc.Click += (_, _) => ProcUtils.ProcessStart("https://xtls.github.io/config/routing.html#ruleobject");
        btnDone.Click += async (_, _) => await DoneAsync();
        btnCancel.Click += (_, _) => Cancelled?.Invoke(this, EventArgs.Empty);
        Loaded += (_, _) =>
        {
            RoutingUi.ForwardWheel(lstPicker, EditorScroll);
            txtRemarks.Focus();
        };
    }

    /// <summary>The view model took the rule.</summary>
    public event EventHandler? Done;

    /// <summary>Edits the view model has not taken yet.</summary>
    public bool HasChanges { get; private set; }

    public event EventHandler? Cancelled;

    private static void AddChips(Panel panel, List<ToggleButton> chips, IEnumerable<string> values, List<string>? selected)
    {
        foreach (var value in values)
        {
            var chip = new ToggleButton
            {
                Content = value,
                IsChecked = selected?.Contains(value) == true,
                Style = (Style)panel.FindResource("Routing.Chip")
            };
            AutomationProperties.SetName(chip, value);
            chips.Add(chip);
            panel.Children.Add(chip);
        }
    }

    private static List<string>? Checked(IEnumerable<ToggleButton> chips)
    {
        var values = chips.Where(chip => chip.IsChecked == true).Select(chip => (string)chip.Content).ToList();
        // As v2rayN's window leaves it: no list rather than an empty one.
        return values.Count > 0 ? values : null;
    }

    #region Outbound picker

    private async Task TogglePickerAsync()
    {
        if (togPicker.IsChecked != true)
        {
            bdPicker.Visibility = Visibility.Collapsed;
            return;
        }

        bdPicker.Visibility = Visibility.Visible;
        try
        {
            _profiles ??= await AppManager.Instance.ProfileModels(string.Empty, string.Empty) ?? [];
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay routing rule outbound picker", ex);
            _profiles = [];
        }
        ShowChoices();
        txtPickerSearch.Focus();
    }

    private void ShowChoices()
    {
        var rows = SvoRayOutboundChoices.Filter(_profiles, txtPickerSearch.Text)
            .Select(choice => new RoutingOutboundRow(choice))
            .ToList();
        lstPicker.ItemsSource = rows;
        txtPickerEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Pick(RoutingOutboundRow row)
    {
        txtOutbound.Text = row.Tag;
        togPicker.IsChecked = false;
        bdPicker.Visibility = Visibility.Collapsed;
        txtOutbound.Focus();
    }

    #endregion Outbound picker

    private async Task DoneAsync()
    {
        // The view model writes into the set's own rule before it checks that the rule matches
        // anything; checked here first, on the lists as it will make them, so a rule left without
        // a condition is not half-changed.
        var protocols = Checked(_protocols);
        static bool HasItems(string? text) => Utils.String2List(text)?.Count > 0;
        var hasCondition = protocols is not null
            || txtPort.Text.TrimEx().IsNotEmpty()
            || (cmbNetwork.SelectedItem as string).IsNotEmpty()
            || HasItems(Utils.Convert2Comma(txtDomain.Text))
            || HasItems(Utils.Convert2Comma(txtIP.Text))
            || HasItems(Utils.ParseProcess(txtProcess.Text));
        if (!hasCondition)
        {
            ShowStatus(string.Format(ResUI.RoutingRuleDetailRequiredTips, "Network/Port/Protocol/Domain/IP/Process"), true);
            return;
        }

        _vm.Remarks = txtRemarks.Text.TrimEx();
        _vm.Enabled = togEnabled.IsChecked == true;
        _vm.AutoSort = togAutoSort.IsChecked == true;
        _vm.RuleType = cmbRuleType.SelectedItem as string;
        // Not trimmed: the outbound is looked up by the profile's name exactly as it is stored.
        _vm.OutboundTag = txtOutbound.Text;
        _vm.Port = txtPort.Text.TrimEx();
        _vm.Network = cmbNetwork.SelectedItem as string ?? string.Empty;
        _vm.Domain = txtDomain.Text;
        _vm.IP = txtIP.Text;
        _vm.Process = txtProcess.Text;
        _vm.ProtocolItems = protocols!;
        _vm.InboundTagItems = Checked(_inboundTags)!;

        _closed = false;
        await _vm.SaveCmd.Execute().ToTask();
        if (!_closed)
        {
            ShowStatus(string.Format(ResUI.RoutingRuleDetailRequiredTips, "Network/Port/Protocol/Domain/IP/Process"), true);
            return;
        }
        Done?.Invoke(this, EventArgs.Empty);
    }

    private void ShowStatus(string message, bool isError)
    {
        txtStatus.Text = message;
        txtStatus.Foreground = isError ? SvoRayPalette.Danger : SvoRayPalette.TextSecondary;
        txtStatus.Visibility = Visibility.Visible;
    }
}

/// <summary>One entry of the outbound picker.</summary>
public sealed class RoutingOutboundRow(SvoRayOutboundChoice choice)
{
    public string Tag => choice.Tag;

    public string? Detail => choice.IsAmbiguous
        ? ResUI.SvoRayRoutingProfileNameNotUnique + (choice.Detail is null ? string.Empty : " · " + choice.Detail)
        : choice.Detail;

    public Brush DetailBrush => choice.IsAmbiguous ? SvoRayPalette.Warning : SvoRayPalette.TextMuted;

    public Visibility DetailVisibility => Detail.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;
}
