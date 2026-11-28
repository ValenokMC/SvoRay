using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The editor of a server of one of the protocols, shown in the window's side panel by the
/// Servers page. It is AddServerWindow (v2rayN) laid out for a 400 px panel: the same
/// AddServerViewModel, the same fields per protocol (see SvoRayServerEditorLayout), saving with
/// its SaveCmd. Fields for experts sit in collapsed groups that only show with "Show settings for
/// experts" on; hidden or not, their values are kept and saved.
/// </summary>
public partial class ServerEditor
{
    private readonly AddServerViewModel _vm;
    private readonly SvoRayServerEditorLayout _layout;

    /// <summary>The server was saved (the view model asked to close).</summary>
    public event EventHandler? Saved;

    /// <summary>"Cancel" was pressed.</summary>
    public event EventHandler? Cancelled;

    /// <summary>The user changed a field since the editor opened (the page asks before closing it).</summary>
    public bool HasEdits { get; private set; }

    public ServerEditor(AddServerViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        var item = vm.SelectedSource;
        _layout = SvoRayServerEditorLayout.For(item.ConfigType);

        // Every list is filled before the bindings come in (DataContext below): a selector bound
        // to a value it does not list yet would drop the value.
        cmbCoreType.ItemsSource = Global.CoreTypes.AppendEmpty();
        cmbNetwork.ItemsSource = Global.Networks;
        cmbRawHeader.ItemsSource = new List<string> { Global.None, Global.RawHeaderHttp };
        var kcpHeaderTypes = new List<string> { Global.None };
        kcpHeaderTypes.AddRange(Global.KcpHeaderTypes);
        cmbKcpHeader.ItemsSource = kcpHeaderTypes;
        cmbXhttpMode.ItemsSource = Global.XhttpMode;
        cmbGrpcMode.ItemsSource = new List<string> { Global.GrpcGunMode, Global.GrpcMultiMode };
        cmbAlpn.ItemsSource = Global.Alpns;
        cmbStreamSecurity.ItemsSource = _layout.StreamSecurities;

        BindProtocol(item);
        ApplyLayout();
        DataContext = vm;
        cmbStreamSecurity.SelectedItem = item.StreamSecurity;

        AttachChoices(btnFingerprint, txtFingerprint, Global.Fingerprints);
        AttachChoices(btnFingerprint2, txtFingerprint2, Global.Fingerprints);
        btnGuidVMess.Click += (_, _) => NewGuid();
        btnGuidVless.Click += (_, _) => NewGuid();
        cmbNetwork.SelectionChanged += (_, _) => UpdateTransport();
        cmbRawHeader.SelectionChanged += (_, _) => UpdateTransport();
        cmbStreamSecurity.SelectionChanged += (_, _) => UpdateSecurity();
        UpdateTransport();
        UpdateSecurity();

        btnSave.Command = vm.SaveCmd;
        btnCancel.Click += (_, _) => Cancelled?.Invoke(this, EventArgs.Empty);
        vm.RequestClose += (_, _) => Dispatcher.Invoke(() => Saved?.Invoke(this, EventArgs.Empty));
        NameFields(this);
        TrackEdits(this, () => HasEdits = true);
        Loaded += (_, _) => txtRemarks.Focus();
    }

    /// <summary>
    /// Calls <paramref name="edited"/> on the first change the user makes to a field. Starts once
    /// the editor is on screen and its bindings have filled the fields, so loading is not an edit.
    /// </summary>
    internal static void TrackEdits(FrameworkElement editor, Action edited)
    {
        var tracking = false;
        RoutedEventHandler changed = (_, _) =>
        {
            if (tracking)
            {
                tracking = false;
                edited();
            }
        };
        editor.AddHandler(TextBoxBase.TextChangedEvent, changed);
        editor.AddHandler(Selector.SelectionChangedEvent, changed);
        editor.AddHandler(ToggleButton.CheckedEvent, changed);
        editor.AddHandler(ToggleButton.UncheckedEvent, changed);
        editor.Loaded += (_, _) => editor.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => tracking = true);
    }

    /// <summary>
    /// Shows the fields of the server's protocol and binds them, that protocol's only, as
    /// AddServerWindow does: TUIC and NaïveProxy both edit CongestionControl from different lists,
    /// and a hidden selector of the other list would clear it.
    /// </summary>
    private void BindProtocol(ProfileItem item)
    {
        Bind(cmbCoreType, ComboBox.TextProperty, nameof(AddServerViewModel.CoreType));

        switch (item.ConfigType)
        {
            case EConfigType.VMess:
                pnlVMess.Visibility = Visibility.Visible;
                cmbVMessSecurity.ItemsSource = Global.VmessSecurities;
                Bind(txtVMessId, TextBox.TextProperty, "SelectedSource.Password");
                Bind(txtAlterId, TextBox.TextProperty, nameof(AddServerViewModel.AlterId));
                Bind(cmbVMessSecurity, ComboBox.TextProperty, nameof(AddServerViewModel.VmessSecurity));
                ShowMux();
                break;

            case EConfigType.Shadowsocks:
                pnlShadowsocks.Visibility = Visibility.Visible;
                cmbSsMethod.ItemsSource = AppManager.Instance.GetShadowsocksSecurities(item);
                Bind(txtSsPassword, TextBox.TextProperty, "SelectedSource.Password");
                Bind(cmbSsMethod, ComboBox.TextProperty, nameof(AddServerViewModel.SsMethod));
                ShowUot();
                ShowMux();
                break;

            case EConfigType.SOCKS:
            case EConfigType.HTTP:
                pnlSocks.Visibility = Visibility.Visible;
                Bind(txtSocksPassword, TextBox.TextProperty, "SelectedSource.Password");
                Bind(txtSocksUser, TextBox.TextProperty, "SelectedSource.Username");
                if (item.ConfigType == EConfigType.HTTP)
                {
                    fldHttpHeaders.Visibility = Visibility.Visible;
                    Bind(txtHttpHeaders, TextBox.TextProperty, nameof(AddServerViewModel.HttpHeadersJson));
                }
                break;

            case EConfigType.VLESS:
                pnlVless.Visibility = Visibility.Visible;
                cmbVlessFlow.ItemsSource = Global.Flows;
                Bind(txtVlessId, TextBox.TextProperty, "SelectedSource.Password");
                Bind(cmbVlessFlow, ComboBox.TextProperty, nameof(AddServerViewModel.Flow));
                Bind(txtVlessEncryption, TextBox.TextProperty, nameof(AddServerViewModel.VlessEncryption));
                ShowMux();
                break;

            case EConfigType.Trojan:
                pnlTrojan.Visibility = Visibility.Visible;
                cmbTrojanFlow.ItemsSource = Global.Flows;
                Bind(txtTrojanPassword, TextBox.TextProperty, "SelectedSource.Password");
                Bind(cmbTrojanFlow, ComboBox.TextProperty, nameof(AddServerViewModel.Flow));
                ShowMux();
                break;

            case EConfigType.Hysteria2:
                pnlHysteria2.Visibility = Visibility.Visible;
                pnlHy2Expert.Visibility = Visibility.Visible;
                Bind(txtHy2Password, TextBox.TextProperty, "SelectedSource.Password");
                Bind(txtHy2Obfs, TextBox.TextProperty, nameof(AddServerViewModel.SalamanderPass));
                Bind(txtHy2Ports, TextBox.TextProperty, nameof(AddServerViewModel.Ports));
                Bind(txtHy2HopInterval, TextBox.TextProperty, nameof(AddServerViewModel.HopInterval));
                Bind(txtHy2Up, TextBox.TextProperty, nameof(AddServerViewModel.UpMbps), nullable: true);
                Bind(txtHy2Down, TextBox.TextProperty, nameof(AddServerViewModel.DownMbps), nullable: true);
                Bind(txtHy2RealmUrl, TextBox.TextProperty, nameof(AddServerViewModel.Hy2RealmUrl));
                Bind(txtGeckoMin, TextBox.TextProperty, nameof(AddServerViewModel.GeckoMinPacketSize));
                Bind(txtGeckoMax, TextBox.TextProperty, nameof(AddServerViewModel.GeckoMaxPacketSize));
                break;

            case EConfigType.TUIC:
                pnlTuic.Visibility = Visibility.Visible;
                cmbTuicCongestion.ItemsSource = Global.TuicCongestionControls;
                Bind(txtTuicId, TextBox.TextProperty, "SelectedSource.Username");
                Bind(txtTuicPassword, TextBox.TextProperty, "SelectedSource.Password");
                Bind(cmbTuicCongestion, ComboBox.TextProperty, nameof(AddServerViewModel.CongestionControl));
                break;

            case EConfigType.WireGuard:
                pnlWireguard.Visibility = Visibility.Visible;
                Bind(txtWgPrivateKey, TextBox.TextProperty, "SelectedSource.Password");
                Bind(txtWgPublicKey, TextBox.TextProperty, nameof(AddServerViewModel.WgPublicKey));
                Bind(txtWgPresharedKey, TextBox.TextProperty, nameof(AddServerViewModel.WgPresharedKey));
                Bind(txtWgReserved, TextBox.TextProperty, nameof(AddServerViewModel.WgReserved));
                Bind(txtWgAddress, TextBox.TextProperty, nameof(AddServerViewModel.WgInterfaceAddress));
                Bind(txtWgMtu, TextBox.TextProperty, nameof(AddServerViewModel.WgMtu));
                Bind(txtWgDns, TextBox.TextProperty, nameof(AddServerViewModel.WgDns));
                break;

            case EConfigType.Anytls:
                pnlAnytls.Visibility = Visibility.Visible;
                Bind(txtAnytlsPassword, TextBox.TextProperty, "SelectedSource.Password");
                break;

            case EConfigType.Naive:
                pnlNaive.Visibility = Visibility.Visible;
                fldInsecureConcurrency.Visibility = Visibility.Visible;
                cmbNaiveCongestion.ItemsSource = Global.NaiveCongestionControls;
                Bind(txtNaiveUser, TextBox.TextProperty, "SelectedSource.Username");
                Bind(txtNaivePassword, TextBox.TextProperty, "SelectedSource.Password");
                Bind(togNaiveQuic, ToggleButton.IsCheckedProperty, nameof(AddServerViewModel.NaiveQuic));
                Bind(cmbNaiveCongestion, ComboBox.TextProperty, nameof(AddServerViewModel.CongestionControl));
                Bind(txtInsecureConcurrency, TextBox.TextProperty, nameof(AddServerViewModel.InsecureConcurrency), nullable: true);
                ShowUot();
                break;

            case EConfigType.MASQUE:
                pnlMasque.Visibility = Visibility.Visible;
                fldMasqueHeaders.Visibility = Visibility.Visible;
                Bind(txtMasqueUser, TextBox.TextProperty, "SelectedSource.Username");
                Bind(txtMasquePassword, TextBox.TextProperty, "SelectedSource.Password");
                Bind(txtMasquePath, TextBox.TextProperty, nameof(AddServerViewModel.MasquePath));
                Bind(txtMasqueHeaders, TextBox.TextProperty, nameof(AddServerViewModel.MasqueHeaders));
                break;
        }
    }

    private void ShowMux()
    {
        togMux.Visibility = Visibility.Visible;
        Bind(togMux, ToggleButton.IsCheckedProperty, nameof(AddServerViewModel.MuxEnabled));
    }

    private void ShowUot()
    {
        togUot.Visibility = Visibility.Visible;
        Bind(togUot, ToggleButton.IsCheckedProperty, nameof(AddServerViewModel.Uot));
    }

    /// <summary>The parts and controls a protocol has (AddServerWindow.InitializeData).</summary>
    private void ApplyLayout()
    {
        pnlTransport.Visibility = _layout.ShowTransport ? Visibility.Visible : Visibility.Collapsed;
        pnlTls.Visibility = _layout.ShowTls ? Visibility.Visible : Visibility.Collapsed;
        bdFinalmask.Visibility = _layout.ShowFinalmask ? Visibility.Visible : Visibility.Collapsed;
        cmbCoreType.IsEnabled = _layout.CoreTypeEnabled;
        fldFingerprint.IsEnabled = _layout.FingerprintEnabled;
        fldAlpn.IsEnabled = _layout.AlpnEnabled;
        togAllowInsecure.IsEnabled = _layout.AllowInsecureEnabled;
    }

    private void UpdateTransport()
    {
        var fields = SvoRayServerEditorLayout.TransportFields(cmbNetwork.SelectedItem?.ToString());
        pnlRaw.Visibility = Show(fields == ESvoRayTransportFields.Raw);
        pnlKcp.Visibility = Show(fields == ESvoRayTransportFields.Kcp);
        pnlWs.Visibility = Show(fields == ESvoRayTransportFields.Ws);
        pnlHttpUpgrade.Visibility = Show(fields == ESvoRayTransportFields.HttpUpgrade);
        pnlXhttp.Visibility = Show(fields == ESvoRayTransportFields.Xhttp);
        pnlGrpc.Visibility = Show(fields == ESvoRayTransportFields.Grpc);
        pnlRawHttp.Visibility = Show(SvoRayServerEditorLayout.ShowRawHttpFields(
            cmbNetwork.SelectedItem?.ToString() ?? Global.DefaultNetwork, cmbRawHeader.SelectedItem?.ToString()));
    }

    private void UpdateSecurity()
    {
        var (tls, reality) = SvoRayServerEditorLayout.SecurityFields(cmbStreamSecurity.SelectedItem?.ToString());
        pnlTlsMore.Visibility = Show(tls);
        pnlRealityMore.Visibility = Show(reality);
        pnlTlsExpert.Visibility = Show(tls);
        pnlRealityExpert.Visibility = Show(reality);
        bdExpertTls.Visibility = Show(_layout.ShowTls && (tls || reality));
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>A new UUID, as AddServerWindow's "Generate" (both id fields; only one is bound).</summary>
    private void NewGuid()
    {
        txtVMessId.Text = txtVlessId.Text = Utils.GetGuid();
    }

    private static void Bind(FrameworkElement target, DependencyProperty property, string path, bool nullable = false)
    {
        var binding = new Binding(path)
        {
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = target is TextBox ? UpdateSourceTrigger.PropertyChanged : UpdateSourceTrigger.Default,
        };
        if (nullable)
        {
            // An emptied number field is "not set", not an error.
            binding.TargetNullValue = string.Empty;
        }
        target.SetBinding(property, binding);
    }

    /// <summary>
    /// A text field with a list of usual values beside it: AddServerWindow's editable selector
    /// (the fingerprint), which takes a value of the list or any other.
    /// </summary>
    private void AttachChoices(Button button, TextBox field, IEnumerable<string> choices)
    {
        button.Click += (_, _) =>
        {
            var menu = new ContextMenu
            {
                Style = (Style)FindResource("Servers.ContextMenu"),
                PlacementTarget = field,
                Placement = PlacementMode.Bottom,
            };
            foreach (var choice in choices)
            {
                var item = new MenuItem
                {
                    Header = choice.IsNullOrEmpty() ? ResUI.SvoRayNone : choice,
                    Style = (Style)FindResource("Servers.MenuItem"),
                };
                item.Click += (_, _) =>
                {
                    field.Text = choice;
                    field.Focus();
                    field.CaretIndex = field.Text.Length;
                };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
    }

    /// <summary>Gives every field its row's name for screen readers.</summary>
    internal static void NameFields(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is HeaderedContentControl { Header: string name, Content: DependencyObject content })
            {
                foreach (var control in Controls(content))
                {
                    if (AutomationProperties.GetName(control).IsNullOrEmpty())
                    {
                        AutomationProperties.SetName(control, name);
                    }
                }
            }
            NameFields(child);
        }
    }

    private static IEnumerable<DependencyObject> Controls(DependencyObject root)
    {
        if (root is TextBox or ComboBox)
        {
            yield return root;
            yield break;
        }
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            foreach (var control in Controls(child))
            {
                yield return control;
            }
        }
    }
}
