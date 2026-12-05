namespace ServiceLib.Common;

/// <summary>
/// A FreeTurn connection: the <c>freeturn://</c> link a FreeTurn server owner hands out. It holds
/// everything the FreeTurn client needs to reach the server through the TURN relay of VK calls,
/// plus the WireGuard config that runs inside that tunnel; only the call link is usually missing.
/// SvoRay keeps it as a WireGuard profile whose endpoint is the local FreeTurn client.
/// The payload is base64url JSON; see the "uri.md" of the free-turn-proxy project.
/// Links come from the clipboard and subscriptions, so every value that ends up on the client's
/// command line is checked against a strict shape here.
/// </summary>
public sealed record SvoRayFreeTurnLink
{
    public const string Scheme = "freeturn://";

    /// <summary>The only payload version the FreeTurn client understands today.</summary>
    public const int Version = 1;

    /// <summary>Where the core reaches the client when the link does not say; the client's own default.</summary>
    public const string DefaultWireGuardEndpoint = "127.0.0.1:9000";

    public const string ProviderVk = "vk";
    public const string ProviderDirect = "direct";

    /// <summary>The client's provider for a WorkSpace guest link; SvoRay picks it from the call link, a link never names it.</summary>
    public const string ProviderWorkspace = "workspace";

    public const int MaxStreams = 64;
    private const int MaxTimingMs = 1000;

    private static readonly string[] _providers = [ProviderVk, ProviderDirect];
    private static readonly string[] _transports = ["tcp", "udp"];
    private static readonly string[] _obfProfiles = ["none", "rtpopus", "rtpopus2", "rtpopus3"];
    private static readonly string[] _dnsModes = ["plain", "doh", "auto"];
    private static readonly Regex _hostPattern = new(@"^(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*$", RegexOptions.CultureInvariant);
    private static readonly Regex _hexKeyPattern = new("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);
    private static readonly Regex _clientIdPattern = new("^[A-Za-z0-9._-]{1,128}$", RegexOptions.CultureInvariant);

    public string Provider { get; init; } = ProviderVk;
    public string Peer { get; init; } = string.Empty;
    public string? Transport { get; init; }
    public string? ObfProfile { get; init; }
    public string? ObfKey { get; init; }
    public int ObfTimingMs { get; init; }
    public int Streams { get; init; }
    public int StreamsPerCred { get; init; }
    public string? ClientId { get; init; }
    public string? DnsMode { get; init; }
    public string? DnsServers { get; init; }
    public string? Name { get; init; }
    public string? CallLink { get; init; }
    public string? WireGuardConfig { get; init; }

    public bool NeedsCallLink => Provider == ProviderVk;

    /// <summary>The host of VK WorkSpace guest links (free-turn-proxy's workspace.InviteHost).</summary>
    public const string WorkspaceHost = "calls.myteam.mail.ru";

    private static readonly Regex _workspaceCode = new("^/join/[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether <paramref name="callLink"/> is a VK WorkSpace guest link
    /// (<c>https://calls.myteam.mail.ru/join/&lt;code&gt;</c>), checked as the client checks it. The
    /// client joins such a call as a guest, through the WorkSpace relay, without a VK account.
    /// </summary>
    public static bool IsWorkspaceLink(string? callLink)
    {
        return IsCallLink(callLink)
            && Uri.TryCreate(callLink, UriKind.Absolute, out var uri)
            && uri.Host.Equals(WorkspaceHost, StringComparison.OrdinalIgnoreCase)
            && uri.IsDefaultPort
            && uri.UserInfo.Length == 0
            && _workspaceCode.IsMatch(uri.AbsolutePath);
    }

    /// <summary>
    /// Whether the client needs the user's VK web session for <paramref name="callLink"/>: since
    /// free-turn-proxy 5.0 a VK call is joined from the user's own VK account. A WorkSpace guest
    /// link and the direct provider need none.
    /// </summary>
    public bool NeedsVkSession(string? callLink) => Provider == ProviderVk && !IsWorkspaceLink(callLink);

    /// <summary>
    /// Reads a <c>freeturn://</c> link. False with a user-facing reason when it is not one,
    /// asks for something SvoRay cannot run (the TCP mode, an unknown version) or carries a value
    /// of the wrong shape.
    /// </summary>
    public static bool TryParse(string? text, out SvoRayFreeTurnLink? link, out string error)
    {
        link = null;
        error = ResUI.SvoRayFreeTurnLinkInvalid;
        var str = text?.Trim() ?? string.Empty;
        if (!str.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        JsonObject? json;
        try
        {
            var payload = str[Scheme.Length..].Trim().TrimEnd('=').Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
            json = JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload))) as JsonObject;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            return false;
        }
        if (json is null || ReadInt(json, "v") != Version)
        {
            return false;
        }

        var mode = ReadString(json, "mode");
        if (mode.IsNotEmpty() && mode != "udp")
        {
            error = ResUI.SvoRayFreeTurnTcpModeUnsupported;
            return false;
        }

        var candidate = new SvoRayFreeTurnLink
        {
            Provider = ReadString(json, "provider") ?? string.Empty,
            Peer = ReadString(json, "peer") ?? string.Empty,
            Transport = ReadString(json, "transport").NullIfEmpty(),
            ObfProfile = ReadString(json, "obf").NullIfEmpty(),
            ObfKey = ReadString(json, "key").NullIfEmpty(),
            ObfTimingMs = ReadInt(json, "timing") ?? 0,
            Streams = ReadInt(json, "n") ?? 0,
            StreamsPerCred = ReadInt(json, "spc") ?? 0,
            ClientId = ReadString(json, "cid").NullIfEmpty(),
            DnsMode = ReadString(json, "dns").NullIfEmpty(),
            DnsServers = ReadString(json, "dnss").NullIfEmpty(),
            // "mcap" (the manual captcha of free-turn-proxy 4) is read past: the client has had
            // no captcha since 5.0, and the flag would stop it.
            Name = ReadString(json, "name").NullIfEmpty(),
            CallLink = ReadString(json, "vk").NullIfEmpty(),
            WireGuardConfig = ReadString(json, "wg").NullIfEmpty(),
        };
        if (!candidate.IsValid())
        {
            return false;
        }
        if (candidate.CallLink is not null && !IsCallLink(candidate.CallLink))
        {
            // A broken call link is dropped, not fatal: the user can type the right one.
            candidate = candidate with { CallLink = null };
        }

        link = candidate;
        error = string.Empty;
        return true;
    }

    /// <summary>The link without the parts SvoRay keeps elsewhere: the WireGuard config and the call link.</summary>
    public string ToLink()
    {
        return ToLink(includeWireGuard: false);
    }

    /// <summary>The link as it can be shared again, with <paramref name="wireGuardConfig"/> inside.</summary>
    public string ToShareLink(string? wireGuardConfig)
    {
        return (this with { WireGuardConfig = wireGuardConfig, CallLink = null }).ToLink(includeWireGuard: true);
    }

    private string ToLink(bool includeWireGuard)
    {
        var json = new JsonObject
        {
            ["v"] = Version,
            ["provider"] = Provider,
            ["peer"] = Peer,
        };
        AddIf(json, "transport", Transport);
        AddIf(json, "obf", ObfProfile);
        AddIf(json, "key", ObfKey);
        if (ObfTimingMs > 0)
        {
            json["timing"] = ObfTimingMs;
        }
        if (Streams > 0)
        {
            json["n"] = Streams;
        }
        if (StreamsPerCred > 0)
        {
            json["spc"] = StreamsPerCred;
        }
        AddIf(json, "cid", ClientId);
        AddIf(json, "dns", DnsMode);
        AddIf(json, "dnss", DnsServers);
        AddIf(json, "name", Name);
        if (includeWireGuard)
        {
            AddIf(json, "wg", WireGuardConfig);
        }

        var bytes = Encoding.UTF8.GetBytes(json.ToJsonString());
        return Scheme + Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>
    /// The FreeTurn client's command line: always <c>-flag=value</c>, so a value can never be
    /// read as another flag. The client listens on <paramref name="listenPort"/> of the loopback
    /// address only; its own DNS goes over DoH unless the link asks otherwise, because a plain
    /// lookup in TUN mode would wait for the very tunnel the client is opening.
    /// <para>
    /// A VK call is joined from the user's VK account: <paramref name="vkSessionFile"/> is the
    /// file with that web session (<see cref="SvoRayVkSession"/>). Only its path is on the command
    /// line, never the cookies; the client reads it and keeps the cookies VK rotates in it. A
    /// WorkSpace guest link goes to the client's workspace provider and needs no session.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> BuildArguments(int listenPort, string? callLink, string? vkSessionFile = null)
    {
        var workspace = Provider == ProviderVk && IsWorkspaceLink(callLink);
        var args = new List<string>
        {
            $"-listen=127.0.0.1:{listenPort}",
            $"-peer={Peer}",
            $"-provider={(workspace ? ProviderWorkspace : Provider)}",
            "-mode=udp",
        };
        if (NeedsCallLink && callLink.IsNotEmpty())
        {
            args.Add($"-links={callLink}");
        }
        if (Transport.IsNotEmpty())
        {
            args.Add($"-transport={Transport}");
        }
        if (Streams > 0)
        {
            args.Add($"-n={Streams}");
        }
        if (NeedsVkSession(callLink) && StreamsPerCred > 0)
        {
            args.Add($"-streams-per-cred={StreamsPerCred}");
        }
        if (ObfProfile.IsNotEmpty() && ObfProfile != "none")
        {
            args.Add($"-obf-profile={ObfProfile}");
            args.Add($"-obf-key={ObfKey}");
            if (ObfTimingMs > 0)
            {
                args.Add($"-obf-timing={ObfTimingMs}ms");
            }
        }
        if (ClientId.IsNotEmpty())
        {
            args.Add($"-client-id={ClientId}");
        }
        args.Add($"-dns-mode={DnsMode ?? "doh"}");
        if (DnsServers.IsNotEmpty())
        {
            args.Add($"-dns-servers={DnsServers}");
        }
        if (NeedsVkSession(callLink) && vkSessionFile.IsNotEmpty())
        {
            args.Add($"-vk-cookies-file={vkSessionFile}");
        }
        return args;
    }

    /// <summary>A call link the client can be given: an https address with nothing that would split it.</summary>
    public static bool IsCallLink(string? text)
    {
        if (text.IsNullOrEmpty() || text!.Length > 512 || text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == ','))
        {
            return false;
        }
        return Uri.TryCreate(text, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.Host.IsNotEmpty();
    }

    /// <summary>A <c>host:port</c> or <c>[v6]:port</c> the client accepts as its peer.</summary>
    public static bool TrySplitPeer(string? peer, out string host, out int port)
    {
        host = string.Empty;
        port = 0;
        if (peer.IsNullOrEmpty() || peer!.Length > 260)
        {
            return false;
        }
        string hostPart;
        string portPart;
        if (peer.StartsWith('['))
        {
            var close = peer.IndexOf("]:", StringComparison.Ordinal);
            if (close < 2)
            {
                return false;
            }
            hostPart = peer[1..close];
            portPart = peer[(close + 2)..];
            if (!IPAddress.TryParse(hostPart, out var v6) || v6.AddressFamily != AddressFamily.InterNetworkV6)
            {
                return false;
            }
        }
        else
        {
            var colon = peer.LastIndexOf(':');
            if (colon < 1 || peer.IndexOf(':') != colon)
            {
                return false;
            }
            hostPart = peer[..colon];
            portPart = peer[(colon + 1)..];
            if (!IPAddress.TryParse(hostPart, out _) && !_hostPattern.IsMatch(hostPart))
            {
                return false;
            }
        }
        if (!int.TryParse(portPart, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out port)
            || port is < 1 or > 65535)
        {
            port = 0;
            return false;
        }
        host = hostPart;
        return true;
    }

    private bool IsValid()
    {
        if (!_providers.Contains(Provider) || !TrySplitPeer(Peer, out _, out _))
        {
            return false;
        }
        if (Transport is not null && !_transports.Contains(Transport))
        {
            return false;
        }
        if (ObfProfile is not null && !_obfProfiles.Contains(ObfProfile))
        {
            return false;
        }
        if (ObfProfile is not null and not "none" && (ObfKey is null || !_hexKeyPattern.IsMatch(ObfKey)))
        {
            return false;
        }
        if (ObfTimingMs is < 0 or > MaxTimingMs || Streams is < 0 or > MaxStreams || StreamsPerCred is < 0 or > MaxStreams)
        {
            return false;
        }
        if (ClientId is not null && !_clientIdPattern.IsMatch(ClientId))
        {
            return false;
        }
        if (DnsMode is not null && !_dnsModes.Contains(DnsMode))
        {
            return false;
        }
        if (DnsServers is not null && !DnsServers.Split(',').All(IsDnsServer))
        {
            return false;
        }
        return Name is null || Name.Length <= 128;
    }

    private static bool IsDnsServer(string server)
    {
        if (IPAddress.TryParse(server, out _))
        {
            return true;
        }
        return TrySplitPeer(server, out var host, out _) && IPAddress.TryParse(host, out _);
    }

    private static void AddIf(JsonObject json, string key, string? value)
    {
        if (value.IsNotEmpty())
        {
            json[key] = value;
        }
    }

    private static string? ReadString(JsonObject json, string key)
    {
        return json[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private static int? ReadInt(JsonObject json, string key)
    {
        return json[key] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
    }
}
