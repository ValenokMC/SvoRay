namespace ServiceLib.Common;

/// <summary>
/// The custom DNS of one core (Xray or sing-box) as the Network page edits it. Unlike the other
/// settings it is not a config field but a DNSItem row in the database, so it is not in
/// SvoRaySettingsCatalog and the page saves it itself. The row belongs to this page alone (the
/// old DNS window aside), so a save writes all of its fields, as that window did.
/// </summary>
/// <remarks>
/// The checks are the DNS window's (DNSSettingViewModel): Xray takes a DNS object with "servers"
/// or plain text without braces; sing-box takes a DNS structure whose servers all have a type,
/// and is stored normalised. Empty means "not set" for both.
/// </remarks>
public sealed class SvoRayCustomDnsEdit : INotifyPropertyChanged
{
    private Snapshot _original = Snapshot.Empty;
    private Snapshot _current = Snapshot.Empty;

    /// <summary>What the last Write took and what it put in the row, until Commit.</summary>
    private (Snapshot From, Snapshot Stored)? _written;

    public SvoRayCustomDnsEdit(ECoreType coreType)
    {
        if (coreType is not (ECoreType.Xray or ECoreType.sing_box))
        {
            throw new ArgumentOutOfRangeException(nameof(coreType), coreType, "Custom DNS exists for Xray and sing-box only.");
        }
        CoreType = coreType;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when a value or the changed state moves.</summary>
    public event EventHandler? Changed;

    public ECoreType CoreType { get; }

    public bool Enabled
    {
        get => _current.Enabled;
        set => Set(_current with { Enabled = value });
    }

    /// <summary>Xray only; sing-box's custom DNS has no such switch.</summary>
    public bool UseSystemHosts
    {
        get => _current.UseSystemHosts;
        set => Set(_current with { UseSystemHosts = value });
    }

    public string DomainStrategy4Freedom
    {
        get => _current.DomainStrategy4Freedom;
        set => Set(_current with { DomainStrategy4Freedom = value ?? string.Empty });
    }

    public string DomainDNSAddress
    {
        get => _current.DomainDNSAddress;
        set => Set(_current with { DomainDNSAddress = value ?? string.Empty });
    }

    public string NormalDNS
    {
        get => _current.NormalDNS;
        set => Set(_current with { NormalDNS = value ?? string.Empty });
    }

    public string TunDNS
    {
        get => _current.TunDNS;
        set => Set(_current with { TunDNS = value ?? string.Empty });
    }

    public bool HasChanges => _current != _original;

    /// <summary>
    /// Takes the stored row (null when there is none yet). Unsaved edits stay, as with the other
    /// settings of a page; with none, the page shows what is stored now.
    /// </summary>
    public void Load(DNSItem? item)
    {
        var stored = Snapshot.From(item);
        var keep = HasChanges;
        _original = stored;
        if (!keep)
        {
            _current = stored;
        }
        Raise();
    }

    public void Discard()
    {
        _current = _original;
        Raise();
    }

    /// <summary>Puts the core's built-in DNS into both fields, as the DNS window's import button does.</summary>
    public void ImportDefaults()
    {
        var (normal, tun) = CoreType == ECoreType.Xray
            // v2rayN ships one Xray sample and uses it for both.
            ? (EmbedUtils.GetEmbedText(Global.DNSV2rayNormalFileName), EmbedUtils.GetEmbedText(Global.DNSV2rayNormalFileName))
            : (EmbedUtils.GetEmbedText(Global.DNSSingboxNormalFileName), EmbedUtils.GetEmbedText(Global.TunSingboxDNSFileName));
        Set(_current with { NormalDNS = normal ?? string.Empty, TunDNS = tun ?? string.Empty });
    }

    /// <summary>Whether both DNS texts are ones the core accepts; the page refuses to save otherwise.</summary>
    public bool IsValid()
        => CoreType == ECoreType.Xray
            ? IsValidXrayDns(NormalDNS) && IsValidXrayDns(TunDNS)
            : IsValidSingboxDns(NormalDNS) && IsValidSingboxDns(TunDNS);

    /// <summary>
    /// Writes the values into the row; the caller then stores it (ConfigHandler.SaveDNSItems) and,
    /// only once that worked, calls <see cref="Commit"/>. Until then the edit keeps its changes,
    /// so a store that fails leaves them on the page for another try.
    /// </summary>
    public void Write(DNSItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.CoreType = CoreType;
        item.Enabled = Enabled;
        item.DomainStrategy4Freedom = DomainStrategy4Freedom;
        item.DomainDNSAddress = DomainDNSAddress;
        if (CoreType == ECoreType.Xray)
        {
            item.UseSystemHosts = UseSystemHosts;
            item.NormalDNS = NormalDNS;
            item.TunDNS = TunDNS;
        }
        else
        {
            item.NormalDNS = NormalizeSingboxDns(NormalDNS);
            item.TunDNS = NormalizeSingboxDns(TunDNS);
        }
        _written = (_current, Snapshot.From(item));
    }

    /// <summary>
    /// The row from the last <see cref="Write"/> is stored: its values become the loaded ones. A
    /// field the user changed again while it was being stored stays changed.
    /// </summary>
    public void Commit()
    {
        if (_written is not { } written)
        {
            throw new InvalidOperationException("Commit follows a Write.");
        }
        var (from, stored) = written;
        _written = null;
        _original = stored;
        if (_current == from)
        {
            // What was written, in the form it was stored (sing-box's JSON normalised).
            _current = stored;
        }
        Raise();
    }

    /// <summary>Xray: empty, a DNS object with "servers", or plain text without braces.</summary>
    public static bool IsValidXrayDns(string? text)
    {
        if (text.IsNullOrEmpty())
        {
            return true;
        }
        if (JsonUtils.ParseJson(text) is JsonObject obj && obj["servers"] is not null)
        {
            return true;
        }
        return !text.Contains('{') && !text.Contains('}');
    }

    /// <summary>sing-box: empty, or a DNS structure with servers that all have a type.</summary>
    public static bool IsValidSingboxDns(string? text)
    {
        if (text.IsNullOrEmpty())
        {
            return true;
        }
        var dns = JsonUtils.Deserialize<Dns4Sbox>(text);
        return dns?.servers is { Count: > 0 } servers && servers.All(server => server.type.IsNotEmpty());
    }

    /// <summary>sing-box's DNS as v2rayN stores it: parsed and written back; empty stays empty.</summary>
    public static string NormalizeSingboxDns(string? text)
        => text.IsNullOrEmpty() ? string.Empty : JsonUtils.Serialize(JsonUtils.Deserialize<Dns4Sbox>(text));

    private void Set(Snapshot next)
    {
        if (next == _current)
        {
            return;
        }
        _current = next;
        Raise();
    }

    private void Raise()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed record Snapshot(
        bool Enabled,
        bool UseSystemHosts,
        string DomainStrategy4Freedom,
        string DomainDNSAddress,
        string NormalDNS,
        string TunDNS)
    {
        public static Snapshot Empty { get; } = new(false, false, string.Empty, string.Empty, string.Empty, string.Empty);

        public static Snapshot From(DNSItem? item) => item is null
            ? Empty
            : new(item.Enabled,
                item.UseSystemHosts,
                item.DomainStrategy4Freedom ?? string.Empty,
                item.DomainDNSAddress ?? string.Empty,
                item.NormalDNS ?? string.Empty,
                item.TunDNS ?? string.Empty);
    }
}
