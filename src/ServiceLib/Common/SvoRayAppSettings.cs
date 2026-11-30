namespace ServiceLib.Common;

/// <summary>
/// The core that runs each protocol, as the App page edits it (v2rayN's "Core type" tab).
/// The page lives for the whole session, so like <see cref="SvoRaySettingsEdit"/> it reads the
/// live list on every showing and writes back only the protocols the user changed.
/// </summary>
public sealed class SvoRayCoreTypeEdit
{
    /// <summary>The protocols v2rayN's tab offers a choice for, in its order, with its labels.</summary>
    public static IReadOnlyList<(EConfigType Type, string Label)> Protocols { get; } =
    [
        (EConfigType.VMess, "VMess"),
        (EConfigType.Custom, "Custom"),
        (EConfigType.Shadowsocks, "Shadowsocks"),
        (EConfigType.SOCKS, "SOCKS"),
        (EConfigType.VLESS, "VLESS"),
        (EConfigType.Trojan, "Trojan"),
        (EConfigType.Hysteria2, "Hysteria2"),
        (EConfigType.WireGuard, "WireGuard"),
        (EConfigType.MASQUE, "MASQUE"),
    ];

    /// <summary>The cores a protocol can run on (v2rayN's list).</summary>
    public static IReadOnlyList<string> Cores => Global.CoreTypes;

    private readonly Dictionary<EConfigType, ECoreType> _original = [];
    private readonly Dictionary<EConfigType, ECoreType> _current = [];

    public event EventHandler? Changed;

    public bool HasChanges => Protocols.Any(p => _original.GetValueOrDefault(p.Type) != _current.GetValueOrDefault(p.Type));

    /// <summary>
    /// Takes the live values; a protocol the user changed and has not saved keeps the user's
    /// choice. A protocol the config has no entry for runs on Xray, as v2rayN assumes.
    /// </summary>
    public void Load(Config config)
    {
        foreach (var (type, _) in Protocols)
        {
            var live = config.CoreTypeItem?.FirstOrDefault(item => item.ConfigType == type)?.CoreType ?? ECoreType.Xray;
            var keep = _original.TryGetValue(type, out var original) && _current[type] != original;
            _original[type] = live;
            if (!keep)
            {
                _current[type] = live;
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public string Get(EConfigType type) => _current.GetValueOrDefault(type, ECoreType.Xray).ToString();

    /// <summary>Sets the core of a protocol by its name in <see cref="Cores"/>; any other name is refused.</summary>
    public void Set(EConfigType type, string? core)
    {
        if (core is null || !Cores.Contains(core) || !Enum.TryParse<ECoreType>(core, out var value))
        {
            throw new ArgumentException($"'{core}' is not a core a protocol can run on.", nameof(core));
        }
        _current[type] = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Discard()
    {
        foreach (var (type, value) in _original)
        {
            _current[type] = value;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Writes the changed protocols into the config (adding an entry where it had none) and
    /// returns them; protocols the user did not touch stay as they are. Like
    /// <see cref="SvoRaySettingsEdit.ApplyTo"/>, the edit keeps its changes until
    /// <see cref="Commit"/> after the config was saved, so a failed save can be tried again.
    /// </summary>
    public IReadOnlyList<EConfigType> ApplyTo(Config config)
    {
        config.CoreTypeItem ??= [];
        var written = new List<EConfigType>();
        foreach (var (type, _) in Protocols)
        {
            var value = _current.GetValueOrDefault(type, ECoreType.Xray);
            if (_original.GetValueOrDefault(type, ECoreType.Xray) == value)
            {
                continue;
            }
            var item = config.CoreTypeItem.FirstOrDefault(entry => entry.ConfigType == type);
            if (item is null)
            {
                config.CoreTypeItem.Add(new CoreTypeItem { ConfigType = type, CoreType = value });
            }
            else
            {
                item.CoreType = value;
            }
            written.Add(type);
        }
        return written;
    }

    /// <summary>The config with the applied values was saved: they become the loaded ones.</summary>
    public void Commit(IEnumerable<EConfigType> written)
    {
        var any = false;
        foreach (var type in written)
        {
            _original[type] = _current.GetValueOrDefault(type, ECoreType.Xray);
            any = true;
        }
        if (any)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>
/// SvoRay's global hotkeys. v2rayN's four system-proxy modes are not offered: SvoRay sets the
/// system proxy itself for its proxy mode and clears it otherwise, so a hotkey that changed it
/// would leave the connection in a state the home screen does not show. In their place come the
/// two things the home screen does: switching the VPN on or off and switching Proxy/TUN.
/// </summary>
public static class SvoRayHotkeys
{
    /// <summary>Switches the VPN on or off, as the tray menu does. Stored as a number like v2rayN's own.</summary>
    public const EGlobalHotkey ToggleVpn = (EGlobalHotkey)100;

    /// <summary>Switches between the proxy and TUN modes, as the home screen's selector does.</summary>
    public const EGlobalHotkey SwitchMode = (EGlobalHotkey)101;

    /// <summary>What the App page offers, in its order.</summary>
    public static IReadOnlyList<EGlobalHotkey> Actions { get; } = [EGlobalHotkey.ShowForm, ToggleVpn, SwitchMode];

    /// <summary>v2rayN's actions SvoRay no longer offers or runs.</summary>
    public static bool IsDropped(EGlobalHotkey action) => action is EGlobalHotkey.SystemProxyClear
        or EGlobalHotkey.SystemProxySet or EGlobalHotkey.SystemProxyUnchanged or EGlobalHotkey.SystemProxyPac;

    /// <summary>Whether an item has a key at all (a modifier alone is not a hotkey).</summary>
    public static bool IsSet(KeyEventItem? item) => item?.KeyCode is int code && code != 0;

    /// <summary>
    /// The hotkeys to store: the page's items for its actions, in its order, without empty ones
    /// and without v2rayN's system-proxy modes. Copies, so the page keeps its own.
    /// </summary>
    public static List<KeyEventItem> Merge(IEnumerable<KeyEventItem> pageItems)
    {
        return pageItems
            .Where(item => Actions.Contains(item.EGlobalHotkey) && IsSet(item))
            .GroupBy(item => item.EGlobalHotkey)
            .Select(group => group.Last())
            .OrderBy(item => Actions.ToList().IndexOf(item.EGlobalHotkey))
            .Select(item => new KeyEventItem
            {
                EGlobalHotkey = item.EGlobalHotkey,
                Alt = item.Alt,
                Control = item.Control,
                Shift = item.Shift,
                KeyCode = item.KeyCode
            })
            .ToList();
    }

    /// <summary>Whether two lists bind the same keys to the same actions (order aside).</summary>
    public static bool SameBindings(IEnumerable<KeyEventItem>? a, IEnumerable<KeyEventItem>? b)
    {
        static string Key(KeyEventItem item) => $"{(int)item.EGlobalHotkey}:{item.Control}:{item.Alt}:{item.Shift}:{item.KeyCode}";
        var left = (a ?? []).Where(IsSet).Select(Key).OrderBy(k => k, StringComparer.Ordinal);
        var right = (b ?? []).Where(IsSet).Select(Key).OrderBy(k => k, StringComparer.Ordinal);
        return left.SequenceEqual(right);
    }
}

/// <summary>What the App page's "geo file updates" block shows of v2rayN's checker.</summary>
public static class SvoRayUpdateChecks
{
    /// <summary>
    /// Only the geo files. Xray and sing-box come with SvoRay's own update in the versions it pins
    /// and tests, and v2rayN's updater would replace them with unchecked latest builds
    /// (CoreInfoManager.GetCheckUpdateCoreTypes); mihomo is not a core SvoRay ships; v2rayN's own
    /// update would replace SvoRay with stock v2rayN (SvoRay updates itself, SvoRayAppUpdate).
    /// </summary>
    public static bool IsShown(CheckUpdateModel model) => model.IsGeoFile;

    /// <summary>
    /// The notice for a failed run of the checker. v2rayN writes the exception's message on its
    /// own row, which SvoRay does not show; the message names what went wrong (a host, a timeout).
    /// </summary>
    public static string FailureText(Exception ex)
        => ex.Message.IsNullOrEmpty() ? ResUI.OperationFailed : $"{ResUI.OperationFailed}: {ex.Message}";

    /// <summary>
    /// Unticks what the page hides, so a run of the checker never touches it: v2rayN ticks every
    /// entry the user has not unticked before, and the hidden ones would otherwise run unseen.
    /// </summary>
    public static void UntickHidden(IEnumerable<CheckUpdateModel> models)
    {
        foreach (var model in models.Where(model => !IsShown(model)))
        {
            model.IsSelected = false;
            model.IsCheckPreRelease = false;
        }
    }
}

/// <summary>The links of the Support page.</summary>
public static class SvoRaySupportLinks
{
    /// <summary>The cores SvoRay ships (build/cores.json); the others of v2rayN's help menu are not part of it.</summary>
    private static readonly ECoreType[] Shipped = [ECoreType.Xray, ECoreType.sing_box];

    /// <summary>
    /// The project page of v2rayN, which SvoRay is built on. Not Global.CoreUrls: there the
    /// v2rayN entry points at SvoRay's own repository, where SvoRay looks for its updates.
    /// </summary>
    public static string V2rayN => $"{Global.GithubUrl}/2dust/v2rayN";

    /// <summary>SvoRay's own project page.</summary>
    public static string SvoRay => $"{Global.GithubUrl}/{SvoRayAppUpdate.Repository}";

    /// <summary>The website of each core SvoRay ships, named as v2rayN's help menu names them.</summary>
    public static IReadOnlyList<(string Name, string Url)> Cores()
        => Shipped.Select(core => (core.ToString().Replace("_", "-"), ProjectUrl(core))).ToList();

    /// <summary>v2rayN's help menu links to a core's project, not to its releases list.</summary>
    public static string ProjectUrl(ECoreType core) => $"{Global.GithubUrl}/{Global.CoreUrls[core]}";

    /// <summary>The FreeTurn client's project (build/cores.json), for someone who wants a server of their own.</summary>
    public static string FreeTurnProject => $"{Global.GithubUrl}/{SvoRayFreeTurnManager.ClientRepository}";

    /// <summary>SvoRay's step-by-step FreeTurn guide, in Russian for <paramref name="language"/> "ru", else in English.</summary>
    public static string FreeTurnGuide(string? language)
        => $"{SvoRay}/blob/main/docs/guide/{(string.Equals(language, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en")}/freeturn.md";
}

/// <summary>Checks and notes for the App page's config fields, the ones v2rayN's settings window made.</summary>
public static class SvoRayAppSettingsRules
{
    private static string Key(string item, string property) => SvoRaySettingsCatalog.KeyOf(item, property);

    /// <summary>
    /// Fields the app reads only when it starts, so a saved change asks for a restart. The same
    /// list v2rayN's settings window answers with "restart needed".
    /// </summary>
    public static IReadOnlyList<string> NeedRestart { get; } =
    [
        Key(nameof(Config.GuiItem), nameof(GUIItem.EnableStatistics)),
        Key(nameof(Config.GuiItem), nameof(GUIItem.DisplayRealTimeSpeed)),
        Key(nameof(Config.UiItem), nameof(UIItem.EnableDragDropSort)),
        Key(nameof(Config.GuiItem), nameof(GUIItem.EnableHWA)),
        Key(nameof(Config.UiItem), nameof(UIItem.CurrentFontFamily)),
    ];

    /// <summary>
    /// The shortest speed test timeout in seconds: ConfigHandler raises anything lower to this at
    /// the next start, so a lower value would not stay.
    /// </summary>
    public const int MinSpeedTestTimeout = 10;

    /// <summary>Whether any of the saved fields needs a restart to take effect.</summary>
    public static bool NeedsRestart(IEnumerable<string> savedKeys) => savedKeys.Any(NeedRestart.Contains);

    /// <summary>
    /// Whether a value is acceptable for the field. Numbers that count something must not be
    /// negative (0 turns the geo update off); a speed test needs at least
    /// <see cref="MinSpeedTestTimeout"/> seconds and the minimum number of parallel tests.
    /// Any other field takes what it is given.
    /// </summary>
    public static bool IsValid(string key, object? value)
    {
        if (value is not int number)
        {
            return true;
        }
        if (key == Key(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.SpeedTestTimeout)))
        {
            return number >= MinSpeedTestTimeout;
        }
        if (key == Key(nameof(Config.SpeedTestItem), nameof(SpeedTestItem.MixedConcurrencyCount)))
        {
            return number >= Global.SpeedTestConcurrencyCountMin;
        }
        if (key == Key(nameof(Config.GuiItem), nameof(GUIItem.TrayMenuServersLimit)))
        {
            return number > 0;
        }
        return number >= 0;
    }
}
