using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The Network section: proxy mode, LAN access, TUN, the kill switch, DNS and the inbound (plan
/// 2.5). Replaces the core, system proxy and TUN tabs of OptionSettingWindow and DNSSettingWindow.
/// See the page contract in SvoRayPage.cs.
/// </summary>
/// <remarks>
/// Three kinds of state: config fields through <see cref="Settings"/> (saved by the base class,
/// only the changed ones); the custom DNS of Xray and sing-box, database rows the page saves
/// itself (<see cref="XrayDns"/>, <see cref="SingboxDns"/>); and the kill switch, which acts at
/// once through the home screen's own switch, as it does there, and is not part of the save bar.
/// </remarks>
public partial class NetworkPage
{
    private const string XrayDnsDocs = "https://xtls.github.io/config/dns.html#dnsobject";
    private const string SingboxDnsDocs = "https://sing-box.sagernet.org/configuration/dns/";

    private const string PassKey = "Inbound.Pass";
    private const string LocalPortKey = "Inbound.LocalPort";
    private const string DestOverrideKey = "Inbound.DestOverride";

    private readonly Dictionary<string, ToggleButton> _sniffingSwitches = [];
    private bool _syncing;

    /// <summary>How long after a click the home screen's kill switch messages are shown here.</summary>
    private static readonly TimeSpan KillSwitchReportTime = TimeSpan.FromSeconds(10);

    private TextBlock? _homeStatus;
    private DateTime _forwardKillSwitchUntil = DateTime.MinValue;

    public NetworkPage()
    {
        Settings = BindSettings(
            // Proxy mode
            LocalPortKey,
            "SystemProxyItem.NotProxyLocalAddress",
            "SystemProxyItem.SystemProxyExceptions",
            "Inbound.SecondLocalPortEnabled",
            "SystemProxyItem.CustomSystemProxyPacPath",
            "SystemProxyItem.SystemProxyAdvancedProtocol",
            // LAN access
            "Inbound.AllowLANConn",
            "Inbound.NewPort4LAN",
            "Inbound.User",
            PassKey,
            // TUN: three for experts, the rest set by SvoRay and shown read-only
            "TunModeItem.IcmpRouting",
            "TunModeItem.IPv4Address",
            "TunModeItem.IPv6Address",
            "TunModeItem.Stack",
            "TunModeItem.Mtu",
            "TunModeItem.AutoRoute",
            "TunModeItem.StrictRoute",
            "TunModeItem.EnableIPv6Address",
            "TunModeItem.EnableLegacyProtect",
            "TunModeItem.RouteExcludeAddress",
            "CoreBasicItem.BindInterface",
            "CoreBasicItem.SendThrough",
            // DNS
            "SimpleDNSItem.UseSystemHosts",
            "SimpleDNSItem.BlockAAAAQuery",
            "SimpleDNSItem.Hosts",
            "SimpleDNSItem.DirectDNS",
            "SimpleDNSItem.RemoteDNS",
            "SimpleDNSItem.BootstrapDNS",
            "SimpleDNSItem.Strategy4Freedom",
            "SimpleDNSItem.Strategy4Proxy",
            "SimpleDNSItem.Strategy4ProxyDial",
            "SimpleDNSItem.ParallelQuery",
            "SimpleDNSItem.ServeStale",
            "SimpleDNSItem.EnableHappyEyeballs",
            "SimpleDNSItem.FakeIP",
            "SimpleDNSItem.FakeIPRange",
            "SimpleDNSItem.BlockBindingQuery",
            "SimpleDNSItem.DirectExpectedIPs",
            "SimpleDNSItem.AddCommonHosts",
            // Inbound
            "Inbound.UdpEnabled",
            "Inbound.SniffingEnabled",
            DestOverrideKey,
            "Inbound.RouteOnly",
            // The core's log and cache
            "CoreBasicItem.LogEnabled",
            "CoreBasicItem.Loglevel",
            "CoreBasicItem.EnableCacheFile4Sbox");

        XrayDns.Changed += (_, _) => OnCustomDnsChanged();
        SingboxDns.Changed += (_, _) => OnCustomDnsChanged();

        InitializeComponent();
        DataContext = this;

        SvoRayPageAnchors.Build(anchors, scroll,
            (ResUI.SvoRayNetAnchorProxy, secProxy),
            (ResUI.SvoRayNetAnchorLan, secLan),
            (ResUI.SvoRayNetAnchorTun, secTun),
            (ResUI.SvoRayKillSwitch, secKillSwitch),
            (ResUI.SvoRayNetAnchorDns, secDns),
            (ResUI.SvoRayNetAnchorInbound, secInbound),
            (ResUI.SvoRayNetAnchorCore, secCore));

        foreach (var protocol in SvoRayNetworkOptions.SniffingProtocols)
        {
            var row = new ToggleButton
            {
                Content = protocol.ToUpperInvariant(),
                Tag = ResUI.TbSettingsDestOverride
            };
            row.SetResourceReference(StyleProperty, "SvoRay.SettingSwitch");
            row.Click += (_, _) => Settings[DestOverrideKey] =
                SvoRayNetworkOptions.WithSniffingProtocol(Settings[DestOverrideKey] as IEnumerable<string>, protocol, row.IsChecked == true);
            _sniffingSwitches[protocol] = row;
            sniffingTypes.Children.Add(row);
        }

        Settings.PropertyChanged += (_, _) => SyncFromSettings();
        pwdLan.PasswordChanged += (_, _) =>
        {
            if (!_syncing)
            {
                Settings[PassKey] = pwdLan.Password;
            }
        };

        btnBrowsePac.Click += BtnBrowsePac_Click;
        btnXrayDnsDocs.Click += (_, _) => ProcUtils.ProcessStart(XrayDnsDocs);
        btnSingboxDnsDocs.Click += (_, _) => ProcUtils.ProcessStart(SingboxDnsDocs);
        btnXrayDnsImport.Click += (_, _) => XrayDns.ImportDefaults();
        btnSingboxDnsImport.Click += (_, _) => SingboxDns.ImportDefaults();
        togKillSwitch.Click += TogKillSwitch_Click;
    }

    /// <summary>The config fields of the page, for XAML: <c>Settings[Inbound.LocalPort]</c>.</summary>
    public SvoRaySettingsBinder Settings { get; }

    public SvoRayCustomDnsEdit XrayDns { get; } = new(ECoreType.Xray);

    public SvoRayCustomDnsEdit SingboxDns { get; } = new(ECoreType.sing_box);

    protected internal override async void OnShown()
    {
        base.OnShown();
        togKillSwitch.IsChecked = AppManager.Instance.Config.SvoRayItem.KillSwitch;
        SyncFromSettings();
        try
        {
            XrayDns.Load(await AppManager.Instance.GetDNSItem(ECoreType.Xray));
            SingboxDns.Load(await AppManager.Instance.GetDNSItem(ECoreType.sing_box));
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay network page: custom DNS", ex);
        }
    }

    protected internal override async Task<bool> SaveChangesAsync()
    {
        if (SvoRayPageChecks.HasInvalidField(this))
        {
            Shell?.ShowStatus(ResUI.SvoRayFixInvalidFields, true);
            return false;
        }
        if (Settings[LocalPortKey] is not int port || !SvoRayNetworkOptions.IsValidLocalPort(port))
        {
            Shell?.ShowStatus(ResUI.FillLocalListeningPort, true);
            return false;
        }
        if ((XrayDns.HasChanges && !XrayDns.IsValid()) || (SingboxDns.HasChanges && !SingboxDns.IsValid()))
        {
            Shell?.ShowStatus(ResUI.FillCorrectDNSText, true);
            return false;
        }

        var dnsSaved = await SaveCustomDnsAsync(XrayDns) | await SaveCustomDnsAsync(SingboxDns);
        var configChanged = Settings.HasChanges;
        var saved = await base.SaveChangesAsync();
        // A config save already reloads a running connection when it needs to; the custom DNS
        // is not a config field, so it asks for its own reload when nothing else did.
        if (dnsSaved && !configChanged && Shell is { } shell)
        {
            await shell.SettingsSavedAsync(reloadsCore: true);
        }
        return saved;
    }

    protected internal override async Task DiscardChangesAsync()
    {
        XrayDns.Discard();
        SingboxDns.Discard();
        SetHasChanges(false);
        await base.DiscardChangesAsync();
    }

    /// <summary>Stores one core's custom DNS when it changed; returns whether it did.</summary>
    private static async Task<bool> SaveCustomDnsAsync(SvoRayCustomDnsEdit edit)
    {
        if (!edit.HasChanges)
        {
            return false;
        }
        var item = await AppManager.Instance.GetDNSItem(edit.CoreType)
            ?? new DNSItem { Remarks = edit.CoreType == ECoreType.Xray ? "V2ray" : "sing-box" };
        edit.Write(item);
        if (await ConfigHandler.SaveDNSItems(AppManager.Instance.Config, item) != 0)
        {
            // The edit keeps its changes, so the save bar stays for another try.
            throw new IOException("The custom DNS could not be stored.");
        }
        edit.Commit();
        return true;
    }

    private void OnCustomDnsChanged()
    {
        SetHasChanges(XrayDns.HasChanges || SingboxDns.HasChanges);
        bdCustomDnsOn.Visibility = XrayDns.Enabled && SingboxDns.Enabled ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>What bindings cannot do: the masked password and the switch per sniffing type.</summary>
    private void SyncFromSettings()
    {
        _syncing = true;
        try
        {
            var pass = Settings[PassKey] as string ?? string.Empty;
            if (pwdLan.Password != pass)
            {
                pwdLan.Password = pass;
            }
            var types = Settings[DestOverrideKey] as IEnumerable<string> ?? [];
            foreach (var (protocol, row) in _sniffingSwitches)
            {
                row.IsChecked = types.Contains(protocol, StringComparer.OrdinalIgnoreCase);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void BtnBrowsePac_Click(object sender, RoutedEventArgs e)
    {
        if (UI.OpenFileDialog(out var fileName, "PAC|*.pac;*.js;*.txt|All|*.*") == true)
        {
            Settings["SystemProxyItem.CustomSystemProxyPacPath"] = fileName;
        }
    }

    /// <summary>
    /// The page's switch is the home screen's: it flips that one and runs its handler, which saves
    /// the setting, puts the filters up or down and reloads a running connection. What that
    /// handler reports about the kill switch on the home screen is shown here too.
    /// </summary>
    private void TogKillSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current.MainWindow is not MainWindow main)
        {
            togKillSwitch.IsChecked = AppManager.Instance.Config.SvoRayItem.KillSwitch;
            return;
        }

        WatchHomeStatus(main.txtSimpleStatus);
        _forwardKillSwitchUntil = DateTime.UtcNow + KillSwitchReportTime;
        // Cleared, so the same message as last time still counts as a new one.
        main.txtSimpleStatus.Text = string.Empty;

        main.togKillSwitch.IsChecked = togKillSwitch.IsChecked;
        main.togKillSwitch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, main.togKillSwitch));
    }

    /// <summary>
    /// Listens to the home screen's status line, once for the page's lifetime, and passes on only
    /// the kill switch's own messages, and only for a short while after this page's switch was used.
    /// </summary>
    private void WatchHomeStatus(TextBlock status)
    {
        if (_homeStatus is not null)
        {
            return;
        }
        _homeStatus = status;
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock)).AddValueChanged(status, (_, _) =>
        {
            var text = status.Text;
            if (DateTime.UtcNow > _forwardKillSwitchUntil
                || (text != ResUI.SvoRayKillSwitchOn && text != ResUI.SvoRayKillSwitchOff && text != ResUI.SvoRayKillSwitchFailed))
            {
                return;
            }
            Shell?.ShowStatus(text, isError: text == ResUI.SvoRayKillSwitchFailed);
        });
    }
}
