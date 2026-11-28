namespace v2rayN.Views.SvoRay;

/// <summary>
/// The Bypass section: fragmentation, the TLS fingerprint and User-Agent, Mux, Hysteria's
/// bandwidth and FreeTurn (plan 2.6). Takes over those fields from the core tab of
/// OptionSettingWindow. See the page contract in SvoRayPage.cs.
/// </summary>
public partial class BypassPage
{
    private const string LengthsKey = "Fragment4RayItem.Lengths";
    private const string DelaysKey = "Fragment4RayItem.Delays";
    private const string MaxSplitKey = "Fragment4RayItem.MaxSplit";
    private const string MuxConcurrencyKey = "Mux4RayItem.Concurrency";
    private const string XudpConcurrencyKey = "Mux4RayItem.XudpConcurrency";
    private const string XudpUdp443Key = "Mux4RayItem.XudpProxyUDP443";

    public BypassPage()
    {
        Settings = BindSettings(
            "CoreBasicItem.EnableFragment",
            "CoreBasicItem.DefFingerprint",
            "Fragment4RayItem.Packets",
            LengthsKey,
            DelaysKey,
            MaxSplitKey,
            "CoreBasicItem.EnableFinalFragment",
            "CoreBasicItem.DefUserAgent",
            MuxConcurrencyKey,
            XudpConcurrencyKey,
            XudpUdp443Key,
            "Mux4SboxItem.Protocol",
            "HysteriaItem.UpMbps",
            "HysteriaItem.DownMbps");

        InitializeComponent();
        DataContext = this;

        SvoRayPageAnchors.Build(anchors, scroll,
            (ResUI.SvoRayBypassFragmentGroup, secFragment),
            (ResUI.SvoRayBypassTlsGroup, secTls),
            (ResUI.SvoRayBypassTransportGroup, secTransport),
            (ResUI.SvoRayBypassFreeTurn, secFreeTurn));
    }

    /// <summary>The config fields of the page, for XAML: <c>Settings[CoreBasicItem.EnableFragment]</c>.</summary>
    public SvoRaySettingsBinder Settings { get; }

    protected internal override async Task<bool> SaveChangesAsync()
    {
        if (SvoRayPageChecks.HasInvalidField(this))
        {
            Shell?.ShowStatus(ResUI.SvoRayFixInvalidFields, true);
            return false;
        }
        if (!SvoRayNetworkOptions.IsValidFragment(
                Settings[LengthsKey] as IEnumerable<string>,
                Settings[DelaysKey] as IEnumerable<string>,
                Settings[MaxSplitKey] as string))
        {
            Shell?.ShowStatus(ResUI.FillFragmentParameterError, true);
            return false;
        }

        // Stored as v2rayN's settings window stores them: no concurrency and no UDP 443 policy
        // rather than 0 and an empty text, so Xray keeps its defaults.
        Settings[MuxConcurrencyKey] = SvoRayNetworkOptions.NormalizeMuxConcurrency(Settings[MuxConcurrencyKey] as int?);
        Settings[XudpConcurrencyKey] = SvoRayNetworkOptions.NormalizeMuxConcurrency(Settings[XudpConcurrencyKey] as int?);
        if (Settings[XudpUdp443Key] is string { Length: 0 })
        {
            Settings[XudpUdp443Key] = null;
        }
        return await base.SaveChangesAsync();
    }
}
