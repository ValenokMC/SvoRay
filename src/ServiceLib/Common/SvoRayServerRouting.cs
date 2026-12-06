namespace ServiceLib.Common;

/// <summary>
/// Routing rules a subscription hands out in the Happ format: which sites go through the VPN,
/// which go direct and which are blocked.
/// </summary>
/// <remarks>
/// The server sends the profile to every client in the <c>routing</c> response header, as
/// <c>happ://routing/onadd/&lt;base64 JSON&gt;</c>. Happ applies it; until now SvoRay read only
/// <c>Support-Url</c> from the same response, so a PC sent everything through the tunnel while a
/// phone on the same subscription kept Russian sites and games direct.
/// </remarks>
public sealed class SvoRayServerRoutingProfile
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Order in which the three groups are matched, e.g. <c>block-proxy-direct</c>.</summary>
    public string RouteOrder { get; set; } = SvoRayServerRouting.DefaultRouteOrder;

    /// <summary>Xray domain strategy, only when it is one the core understands.</summary>
    public string? DomainStrategy { get; set; }

    public List<string> DirectSites { get; set; } = [];
    public List<string> DirectIp { get; set; } = [];
    public List<string> ProxySites { get; set; } = [];
    public List<string> ProxyIp { get; set; } = [];
    public List<string> BlockSites { get; set; } = [];
    public List<string> BlockIp { get; set; } = [];

    /// <summary>Geo files the lists were written against; their categories are not in the stock files.</summary>
    public string? GeositeUrl { get; set; }
    public string? GeoipUrl { get; set; }

    /// <summary>
    /// Rules in their own order, taken from the routing section of a JSON config the subscription
    /// sent (Happ's header has only the six lists above). Matched after those lists.
    /// </summary>
    public List<SvoRayServerRule> Rules { get; set; } = [];

    /// <summary>What validation left out, for the log; never stored.</summary>
    [JsonIgnore]
    public List<string> Dropped { get; } = [];

    public bool HasRules =>
        DirectSites.Count + DirectIp.Count + ProxySites.Count + ProxyIp.Count + BlockSites.Count + BlockIp.Count
        + Rules.Count > 0;
}

/// <summary>
/// One rule of a server's routing: matchers that all have to match, and where the traffic goes.
/// Only domain, IP, port, network and protocol matchers; nothing that names a local file, an
/// inbound or a process.
/// </summary>
public sealed class SvoRayServerRule
{
    /// <summary><see cref="Global.ProxyTag"/>, <see cref="Global.DirectTag"/> or <see cref="Global.BlockTag"/>.</summary>
    public string Outbound { get; set; } = Global.ProxyTag;

    public List<string> Domain { get; set; } = [];
    public List<string> Ip { get; set; } = [];

    /// <summary>Xray syntax: <c>443</c>, <c>80,443</c>, <c>1000-2000</c>.</summary>
    public string? Port { get; set; }

    /// <summary><c>tcp</c>, <c>udp</c> or <c>tcp,udp</c>.</summary>
    public string? Network { get; set; }

    /// <summary>Sniffed protocols: http, tls, quic, bittorrent.</summary>
    public List<string> Protocol { get; set; } = [];
}

public static class SvoRayServerRouting
{
    public const string HeaderName = "routing";
    public const string EnableHeaderName = "routing-enable";
    public const string DefaultRouteOrder = "block-proxy-direct";

    /// <summary>
    /// The profile's geo files live next to the stock ones under their own names and are reached
    /// with Xray's <c>ext:</c> syntax. Replacing <c>geosite.dat</c> instead would break every other
    /// rule set that relies on the stock categories.
    /// </summary>
    public const string GeoSiteFileName = "svoray_geosite.dat";
    public const string GeoIpFileName = "svoray_geoip.dat";

    private const int MaxHeaderLength = 256 * 1024;
    private const int MaxEntries = 5000;
    private const int MaxEntryLength = 256;
    private const long MaxGeoFileBytes = 64L * 1024 * 1024;
    private const int MaxRules = 1000;

    private static readonly string[] RuleOutbounds = [Global.ProxyTag, Global.DirectTag, Global.BlockTag];
    private static readonly string[] Networks = ["tcp", "udp", "tcp,udp"];
    private static readonly string[] Protocols = ["http", "tls", "quic", "bittorrent"];
    private static readonly Regex PortPattern = new(@"^\d{1,5}(-\d{1,5})?(,\d{1,5}(-\d{1,5})?)*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// A provider's geo file this old is downloaded again: providers update the file behind the
    /// same URL. A little under a day, so a PC that connects at the same hour every day still
    /// gets each day's file.
    /// </summary>
    public static readonly TimeSpan MaxGeoFileAge = TimeSpan.FromHours(20);

    /// <summary>How soon a background refresh that failed (offline, provider down) is tried again.</summary>
    public static readonly TimeSpan GeoFileRetryDelay = TimeSpan.FromHours(1);

    private static readonly Lock _geoRefreshLock = new();
    private static readonly Dictionary<string, DateTime> _geoRefreshAttempts = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] Schemes = ["happ://routing/onadd/", "happ://routing/add/"];
    private static readonly string[] Groups = ["block", "proxy", "direct"];

    /// <summary>
    /// What to store for a subscription after an update: the validated profile as JSON, or null
    /// when the server sent none, switched it off or sent something unusable.
    /// </summary>
    public static string? FromHeaders(string? routing, string? enable)
    {
        var flag = enable?.Trim();
        if (flag.IsNotEmpty() && (flag!.Equals("false", StringComparison.OrdinalIgnoreCase) || flag == "0"))
        {
            return null;
        }

        var profile = ParseHeader(routing);
        return profile is null ? null : JsonUtils.Serialize(profile, false);
    }

    /// <summary>
    /// <see cref="FromHeaders"/>, and when the server sent no profile there, the routing rules of
    /// a JSON config in the subscription body, converted to a profile and checked the same way.
    /// </summary>
    public static string? FromSubscription(string? routing, string? enable, string? body)
    {
        var flag = enable?.Trim();
        if (flag.IsNotEmpty() && (flag!.Equals("false", StringComparison.OrdinalIgnoreCase) || flag == "0"))
        {
            return null;
        }

        var profile = ParseHeader(routing) ?? FromConfig(SvoRayConfigRouting.FromConfigBody(body));
        return profile is null ? null : JsonUtils.Serialize(profile, false);
    }

    /// <summary>A converted profile through the same checks as one from the header.</summary>
    public static SvoRayServerRoutingProfile? FromConfig(SvoRayServerRoutingProfile? converted)
    {
        return converted is null ? null : Parse(JsonUtils.Serialize(converted, false));
    }

    public static SvoRayServerRoutingProfile? ParseHeader(string? value)
    {
        var text = value?.Trim();
        if (text.IsNullOrEmpty() || text!.Length > MaxHeaderLength)
        {
            return null;
        }

        var scheme = Schemes.FirstOrDefault(s => text.StartsWith(s, StringComparison.OrdinalIgnoreCase));
        if (scheme is null)
        {
            return null;
        }

        var json = DecodeBase64(text[scheme.Length..]);
        return json is null ? null : Parse(json);
    }

    /// <summary>Reads a profile, either fresh from the server or as stored on the subscription.</summary>
    public static SvoRayServerRoutingProfile? Parse(string? json)
    {
        if (json.IsNullOrEmpty())
        {
            return null;
        }

        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json!) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
        if (root is null)
        {
            return null;
        }

        var profile = new SvoRayServerRoutingProfile
        {
            Name = Text(root, "Name") ?? string.Empty,
            RouteOrder = NormalizeRouteOrder(Text(root, "RouteOrder")),
            DomainStrategy = Global.DomainStrategies.FirstOrDefault(s =>
                s.Equals(Text(root, "DomainStrategy"), StringComparison.OrdinalIgnoreCase)),
            DirectSites = Entries(root, "DirectSites"),
            DirectIp = Entries(root, "DirectIp"),
            ProxySites = Entries(root, "ProxySites"),
            ProxyIp = Entries(root, "ProxyIp"),
            BlockSites = Entries(root, "BlockSites"),
            BlockIp = Entries(root, "BlockIp"),
            GeositeUrl = HttpsUrl(Text(root, "Geositeurl") ?? Text(root, "GeositeUrl")),
            GeoipUrl = HttpsUrl(Text(root, "Geoipurl") ?? Text(root, "GeoipUrl")),
        };
        if (profile.Name.Length > MaxEntryLength)
        {
            profile.Name = profile.Name[..MaxEntryLength];
        }

        // Happ lists work as in Happ itself, zones such as domain:ru included; only a matcher that
        // takes the whole internet out of the tunnel is refused.
        profile.DirectSites = Narrow(profile.DirectSites, e => SvoRayRuleWidth.IsTooWideDomain(e, SvoRayRuleWidth.RuleSource.HappProfile), profile.Dropped);
        profile.DirectIp = Narrow(profile.DirectIp, e => SvoRayRuleWidth.IsTooWideIp(e, SvoRayRuleWidth.RuleSource.HappProfile), profile.Dropped);
        profile.Rules = Rules(root, profile.Dropped);

        return profile.HasRules ? profile : null;
    }

    private static List<SvoRayServerRule> Rules(JsonObject root, List<string> dropped)
    {
        var rules = new List<SvoRayServerRule>();
        if (Field(root, "Rules") is not JsonArray array)
        {
            return rules;
        }

        foreach (var item in array.OfType<JsonObject>().Take(MaxRules))
        {
            var outbound = RuleOutbounds.FirstOrDefault(o => o.Equals(Text(item, "Outbound"), StringComparison.OrdinalIgnoreCase));
            var port = Text(item, "Port");
            var network = Text(item, "Network") is { } networkText
                ? string.Join(",", networkText.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries).Order())
                : null;
            var rule = new SvoRayServerRule
            {
                Outbound = outbound ?? Global.ProxyTag,
                Domain = Entries(item, "Domain"),
                Ip = Entries(item, "Ip"),
                Port = port.IsNotEmpty() && port!.Length <= MaxEntryLength && PortPattern.IsMatch(port) ? port : null,
                Network = Networks.FirstOrDefault(n => n == network),
                Protocol = Entries(item, "Protocol").Where(p => Protocols.Contains(p.ToLowerInvariant()))
                    .Select(p => p.ToLowerInvariant()).ToList(),
            };
            // A matcher that was sent but could not be read would make the rule wider; leave it out.
            var unreadable = outbound is null
                             || (port.IsNotEmpty() && rule.Port is null)
                             || (network.IsNotEmpty() && rule.Network is null)
                             || (Field(item, "Protocol") is JsonArray { Count: > 0 } && rule.Protocol.Count == 0);
            if (unreadable)
            {
                dropped.Add($"rule {JsonUtils.Serialize(item, false)}");
                continue;
            }

            if (rule.Outbound == Global.DirectTag)
            {
                var sites = rule.Domain.Count;
                var ips = rule.Ip.Count;
                rule.Domain = Narrow(rule.Domain, e => SvoRayRuleWidth.IsTooWideDomain(e), dropped);
                rule.Ip = Narrow(rule.Ip, e => SvoRayRuleWidth.IsTooWideIp(e), dropped);
                // Direct needs a site or an address of its own: a port, network or protocol alone
                // covers every destination, and a rule whose every entry was too wide is gone.
                if (rule.Domain.Count + rule.Ip.Count == 0)
                {
                    if (sites + ips == 0)
                    {
                        dropped.Add($"direct rule without sites or addresses ({rule.Port} {rule.Network} {string.Join(",", rule.Protocol)})".Trim());
                    }
                    continue;
                }
            }
            else if (rule.Domain.Count + rule.Ip.Count + rule.Protocol.Count == 0 && rule.Port is null && rule.Network is null)
            {
                dropped.Add($"{rule.Outbound} rule without matchers");
                continue;
            }
            rules.Add(rule);
        }
        return rules;
    }

    private static List<string> Narrow(List<string> entries, Func<string, bool> tooWide, List<string> dropped)
    {
        var kept = new List<string>(entries.Count);
        foreach (var entry in entries)
        {
            if (tooWide(entry))
            {
                dropped.Add($"direct {entry}");
            }
            else
            {
                kept.Add(entry);
            }
        }
        return kept;
    }

    /// <summary>
    /// Rewrites <c>geosite:</c>/<c>geoip:</c> entries to the profile's own file, keeping only
    /// categories that file actually contains. Xray refuses to start on a single unknown
    /// category, so dropping one is the difference between a missing rule and no connection.
    /// </summary>
    /// <param name="entries">Entries of one list from the profile.</param>
    /// <param name="prefix"><c>geosite:</c> or <c>geoip:</c>.</param>
    /// <param name="fileName">
    /// The profile's geo file for that prefix, or null when the profile names none and its
    /// categories are checked against the stock file and kept as they are.
    /// </param>
    /// <param name="tags">Categories present in the file, or null when the file is unavailable.</param>
    /// <param name="dropped">Entries that were left out, for the log.</param>
    public static List<string> RewriteGeo(IEnumerable<string> entries, string prefix, string? fileName,
        IReadOnlySet<string>? tags, List<string> dropped)
    {
        var result = new List<string>();
        foreach (var entry in entries)
        {
            // A server must not point the core at an arbitrary local file.
            if (entry.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))
            {
                dropped.Add(entry);
                continue;
            }

            if (!entry.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(entry);
                continue;
            }

            var category = entry[prefix.Length..];
            var bare = category.Split('@')[0];
            if (tags is not null && bare.IsNotEmpty() && tags.Contains(bare))
            {
                result.Add(fileName is null ? entry : $"ext:{fileName}:{category}");
            }
            else
            {
                dropped.Add(entry);
            }
        }
        return result;
    }

    /// <summary>
    /// Category names inside a geosite/geoip file: both are a protobuf list whose entries start
    /// with the category as field 1. Returns an empty set for a missing or malformed file.
    /// </summary>
    public static HashSet<string> ReadGeoTags(string path)
    {
        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!SvoRayPaths.IsLocalPath(path) || !File.Exists(path))
            {
                return tags;
            }
            var data = File.ReadAllBytes(path);
            var i = 0;
            while (i < data.Length)
            {
                var key = ReadVarint(data, ref i);
                if (key != 0x0A)
                {
                    tags.Clear();
                    return tags;
                }
                var length = (int)ReadVarint(data, ref i);
                var end = checked(i + length);
                if (length < 0 || end > data.Length)
                {
                    tags.Clear();
                    return tags;
                }

                var j = i;
                if (ReadVarint(data, ref j) == 0x0A)
                {
                    var nameLength = (int)ReadVarint(data, ref j);
                    if (nameLength > 0 && j + nameLength <= end)
                    {
                        tags.Add(Encoding.UTF8.GetString(data, j, nameLength));
                    }
                }
                i = end;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException
                                       or IndexOutOfRangeException)
        {
            tags.Clear();
        }
        return tags;
    }

    /// <summary>
    /// Downloads the profile's geo files when they are missing or the server switched to other
    /// ones, and starts a background refresh of those older than <see cref="MaxGeoFileAge"/>.
    /// A failed download keeps whatever was there before; the rules then fall back to the
    /// categories that file has, or lose the geo entries altogether.
    /// </summary>
    /// <returns>The background refreshes it started; connecting does not wait for them.</returns>
    public static async Task<IReadOnlyList<Task>> EnsureGeoFilesAsync(SvoRayServerRoutingProfile profile)
    {
        var site = await EnsureGeoFileAsync(profile.GeositeUrl, Utils.GetBinPath(GeoSiteFileName), DownloadGeoFileAsync);
        var ip = await EnsureGeoFileAsync(profile.GeoipUrl, Utils.GetBinPath(GeoIpFileName), DownloadGeoFileAsync);
        return new[] { site, ip }.OfType<Task>().ToList();
    }

    /// <summary>
    /// Whether a provider's geo file written at <paramref name="lastWriteUtc"/> is due for a
    /// refresh. A file dated far in the future (the clock was wrong when it was written) is too,
    /// or it would not be refreshed again for as long.
    /// </summary>
    public static bool IsGeoFileStale(DateTime lastWriteUtc, DateTime nowUtc)
    {
        var age = nowUtc - lastWriteUtc;
        return age >= MaxGeoFileAge || age <= -MaxGeoFileAge;
    }

    /// <summary><see cref="EnsureGeoFilesAsync"/> for one file, with the download passed in.</summary>
    /// <returns>
    /// The background refresh it started for a stale file, so a test can wait for it; null when
    /// it started none. Connecting never waits for it: the refreshed file is used from the next
    /// reload on.
    /// </returns>
    public static async Task<Task?> EnsureGeoFileAsync(string? url, string path, Func<string, Task<byte[]?>> download)
    {
        // The files live in SvoRay's own bin folder; anything else is refused before it is written.
        if (url.IsNullOrEmpty() || !SvoRayPaths.IsLocalPath(path))
        {
            return null;
        }

        var current = false;
        try
        {
            var marker = path + ".url";
            current = File.Exists(path) && File.Exists(marker)
                && (await File.ReadAllTextAsync(marker)).Trim() == url
                && ReadGeoTags(path).Count > 0;
        }
        catch (IOException)
        {
        }

        if (!current)
        {
            // Missing, broken or another URL: the rules are built from this file, so wait for it.
            await ReplaceGeoFileAsync(url!, path, download);
            return null;
        }

        if (!IsGeoFileStale(File.GetLastWriteTimeUtc(path), DateTime.UtcNow))
        {
            return null;
        }

        lock (_geoRefreshLock)
        {
            // One refresh at a time per file, and not again soon after one that failed.
            var now = DateTime.UtcNow;
            if (_geoRefreshAttempts.TryGetValue(path, out var last) && now >= last && now - last < GeoFileRetryDelay)
            {
                return null;
            }
            _geoRefreshAttempts[path] = now;
        }
        return Task.Run(async () =>
        {
            if (await ReplaceGeoFileAsync(url!, path, download))
            {
                Logging.SaveLog($"SvoRay: {Path.GetFileName(path)} refreshed in the background, used from the next reload");
            }
        });
    }

    /// <summary>
    /// Downloads <paramref name="url"/> over <paramref name="path"/>. The file is replaced only by
    /// one that downloaded completely and has categories in it; anything else keeps the old one.
    /// </summary>
    private static async Task<bool> ReplaceGeoFileAsync(string url, string path, Func<string, Task<byte[]?>> download)
    {
        // A name of its own, so a background refresh and a connect never write the same file.
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var data = await download(url);
            if (data is null)
            {
                return false;
            }

            await File.WriteAllBytesAsync(temp, data);
            if (ReadGeoTags(temp).Count == 0)
            {
                return false;
            }
            File.Move(temp, path, true);
            await File.WriteAllTextAsync(path + ".url", url);
            return true;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay geo file", ex);
            return false;
        }
        finally
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static async Task<byte[]?> DownloadGeoFileAsync(string url)
    {
        // Direct first: at connect time the tunnel is usually not up yet. Through the local
        // proxy second, for a host that is blocked where the user is.
        foreach (var viaProxy in new[] { false, true })
        {
            try
            {
                if (await DownloadAsync(url, viaProxy) is { } data)
                {
                    return data;
                }
            }
            catch (Exception ex)
            {
                Logging.SaveLog("SvoRay geo file", ex);
            }
        }
        return null;
    }

    private static async Task<byte[]?> DownloadAsync(string url, bool viaProxy)
    {
        var handler = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All };
        if (viaProxy)
        {
            var port = AppManager.Instance.GetLocalPort(EInboundProtocol.socks);
            if (!await IsListeningAsync(port))
            {
                return null;
            }
            handler.Proxy = new WebProxy($"socks5://{Global.Loopback}:{port}");
            handler.UseProxy = true;
        }
        else
        {
            handler.UseProxy = false;
        }

        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.TryParseAdd(Utils.GetVersion(false).Replace(' ', '/'));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxGeoFileBytes)
        {
            return null;
        }
        var data = await response.Content.ReadAsByteArrayAsync();
        return data.Length is > 0 and <= (int)MaxGeoFileBytes ? data : null;
    }

    private static async Task<bool> IsListeningAsync(int port)
    {
        try
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await client.ConnectAsync(Global.Loopback, port, cts.Token);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    private static ulong ReadVarint(byte[] data, ref int i)
    {
        ulong result = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            var b = data[i++];
            result |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80)
            {
                return result;
            }
        }
        throw new OverflowException("varint is too long");
    }

    private static string? DecodeBase64(string text)
    {
        var value = text.Trim().Replace('-', '+').Replace('_', '/');
        value = value.PadRight(value.Length + (4 - value.Length % 4) % 4, '=');
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static JsonNode? Field(JsonObject root, string name)
    {
        foreach (var (key, node) in root)
        {
            if (key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }
        }
        return null;
    }

    private static string? Text(JsonObject root, string name)
    {
        return Field(root, name) is JsonValue value && value.TryGetValue<string>(out var text)
            ? text.Trim()
            : null;
    }

    private static List<string> Entries(JsonObject root, string name)
    {
        if (Field(root, name) is not JsonArray array)
        {
            return [];
        }

        return array
            .Select(node => node is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : null)
            .Where(IsAcceptableEntry)
            .Select(s => s!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxEntries)
            .ToList();
    }

    /// <summary>
    /// A matcher, not free text: no spaces, quotes or control characters that could change the
    /// meaning of the generated core config. A backslash is allowed only in a <c>regexp:</c>
    /// matcher (<c>regexp:\.ru$</c>); the configs are written by the JSON serializer, which
    /// escapes it, and nothing builds a path or a command line from an entry.
    /// </summary>
    private static bool IsAcceptableEntry(string? entry)
    {
        // '#' marks a comment the generators skip; a rule left with only its port would match all.
        if (entry.IsNullOrEmpty() || entry![0] == '#' || entry.Length > MaxEntryLength)
        {
            return false;
        }
        var regex = entry.StartsWith("regexp:", StringComparison.OrdinalIgnoreCase);
        return entry.All(c => c is > ' ' and < '\u007F' and not ('"' or '\'' or '`' or ',')
                              && (c != '\\' || regex));
    }

    private static string? HttpsUrl(string? value)
    {
        return value.IsNotEmpty() && value!.Length <= 2048
               && Uri.TryCreate(value, UriKind.Absolute, out var uri)
               && uri.Scheme == Uri.UriSchemeHttps && uri.Host.IsNotEmpty()
            ? uri.AbsoluteUri
            : null;
    }

    private static string NormalizeRouteOrder(string? value)
    {
        var parts = value?.ToLowerInvariant().Split('-', StringSplitOptions.TrimEntries) ?? [];
        return parts.Length == Groups.Length && Groups.All(parts.Contains)
            ? string.Join('-', parts)
            : DefaultRouteOrder;
    }
}
