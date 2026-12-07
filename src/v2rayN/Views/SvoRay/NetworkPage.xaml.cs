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

    private const string AllowLanKey = "Inbound.AllowLANConn";
    private const string NewPort4LanKey = "Inbound.NewPort4LAN";
    private const string UserKey = "Inbound.User";
    private const string PassKey = "Inbound.Pass";
    private const string LocalPortKey = "Inbound.LocalPort";
    private const string DestOverrideKey = "Inbound.DestOverride";

    private readonly Dictionary<string, ToggleButton> _sniffingSwitches = [];
    private bool _syncing;
    private bool _lanWasOn = true;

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
            AllowLanKey,
            NewPort4LanKey,
            UserKey,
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
            // Kill switch: SSH to the server's address, for experts
            "SvoRayItem.KillSwitchServerSsh",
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
        btnLanNewPassword.Click += (_, _) => Settings[PassKey] = SvoRayLanAccess.GeneratePassword();

        btnBrowsePac.Click += BtnBrowsePac_Click;
        btnXrayDnsDocs.Click += (_, _) => SvoRayUrlOpener.Open(XrayDnsDocs);
        btnSingboxDnsDocs.Click += (_, _) => SvoRayUrlOpener.Open(SingboxDnsDocs);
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
        if (Settings[AllowLanKey] is true
            && ((Settings[UserKey] as string).IsNullOrEmpty() || (Settings[PassKey] as string).IsNullOrEmpty()))
        {
            Shell?.ShowStatus(ResUI.SvoRayNetLanNeedsLogin, true);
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

    /// <summary>
    /// What bindings cannot do: LAN access switched on gets its own port and a login (a password
    /// is generated, so it is never open without one), the address other devices use, and the
    /// switch per sniffing type.
    /// </summary>
    private void SyncFromSettings()
    {
        if (_syncing)
        {
            return;
        }
        _syncing = true;
        try
        {
            var lanOn = Settings[AllowLanKey] is true;
            if (lanOn && !_lanWasOn)
            {
                var inbound = new InItem
                {
                    AllowLANConn = true,
                    NewPort4LAN = Settings[NewPort4LanKey] is true,
                    User = Settings[UserKey] as string ?? string.Empty,
                    Pass = Settings[PassKey] as string ?? string.Empty,
                };
                if (SvoRayLanAccess.EnsureCredentials(inbound))
                {
                    Settings[NewPort4LanKey] = inbound.NewPort4LAN;
                    Settings[UserKey] = inbound.User;
                    Settings[PassKey] = inbound.Pass;
                }
            }
            _lanWasOn = lanOn;
            var port = Settings[LocalPortKey] is int local ? local + (int)EInboundProtocol.socks3 : 0;
            txtLanAddress.Text = string.Format(ResUI.SvoRayNetLanAddress, port);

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
    /// the setting, puts the filters up or down, reloads a running connection and says how it went
    /// in the shell's notice, which every section shows.
    /// </summary>
    private void TogKillSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current.MainWindow is not MainWindow main)
        {
            togKillSwitch.IsChecked = AppManager.Instance.Config.SvoRayItem.KillSwitch;
            return;
        }

        main.togKillSwitch.IsChecked = togKillSwitch.IsChecked;
        main.togKillSwitch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, main.togKillSwitch));
    }
}
