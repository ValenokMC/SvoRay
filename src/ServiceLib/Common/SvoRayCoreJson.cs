namespace ServiceLib.Common;

/// <summary>
/// Core JSON that SvoRay did not write: servers from a subscription body, pasted text or a QR
/// code, custom outbound files, and custom configs saved before SvoRay stopped accepting full
/// configs from subscriptions.
/// </summary>
/// <remarks>
/// The cores run elevated, and their config can name local files, open listeners and enable
/// management APIs. Only SvoRay decides those, so a server keeps the fields that describe how to
/// reach it, and a custom config loses everything that reaches outside the tunnel.
/// </remarks>
public static class SvoRayCoreJson
{
    /// <summary>Xray outbound protocols that are servers; freedom, blackhole, dns and loopback are not.</summary>
    private static readonly HashSet<string> XrayProtocols = new(StringComparer.OrdinalIgnoreCase)
    {
        "vless", "vmess", "trojan", "shadowsocks", "socks", "http", "wireguard", "hysteria",
    };

    private static readonly HashSet<string> XrayOutboundFields = new(StringComparer.Ordinal)
    {
        "tag", "protocol", "settings", "streamSettings", "mux", "targetStrategy",
    };

    /// <summary>sing-box outbound types that are servers; tor and the local ones are not.</summary>
    private static readonly HashSet<string> SingboxTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "vless", "vmess", "trojan", "shadowsocks", "socks", "http", "hysteria", "hysteria2", "tuic",
        "anytls", "shadowtls", "wireguard", "naive", "ssh",
    };

    private static readonly HashSet<string> SingboxOutboundFields = new(StringComparer.Ordinal)
    {
        // Server and transport.
        "type", "tag", "server", "server_port", "server_ports", "network", "tls", "multiplex", "transport",
        "packet_encoding", "udp_over_tcp",
        // Dialing; detour and bind_interface are set again by SvoRay when it builds the config.
        "detour", "bind_interface", "connect_timeout", "tcp_fast_open", "tcp_multi_path", "udp_fragment",
        "domain_resolver", "domain_strategy", "fallback_delay",
        // Credentials and protocol options.
        "uuid", "password", "username", "user", "method", "flow", "security", "alter_id", "global_padding",
        "authenticated_length", "version", "plugin", "plugin_opts", "headers", "path", "auth", "auth_str", "obfs",
        "hop_interval", "up", "down", "up_mbps", "down_mbps", "recv_window_conn", "recv_window",
        "disable_mtu_discovery", "brutal_debug", "congestion_control", "udp_relay_mode", "udp_over_stream",
        "zero_rtt_handshake", "heartbeat", "idle_session_check_interval", "idle_session_timeout",
        "min_idle_session", "local_address", "address", "private_key", "peer_public_key", "pre_shared_key",
        "reserved", "mtu", "peers", "gso", "workers", "udp_timeout", "persistent_keepalive_interval",
        "private_key_passphrase", "host_key", "host_key_algorithms", "client_version", "insecure_concurrency",
        "extra_headers", "quic", "quic_congestion_control",
    };

    /// <summary>Fields anywhere in core JSON that name a local file or folder, or download into one.</summary>
    private static readonly HashSet<string> FileFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "masterKeyLog", "key_log", "data_directory", "state_directory", "executable_path", "external_ui",
        "external_ui_download_url", "external_ui_download_detour",
    };

    private static readonly HashSet<string> XrayConfigFields = new(StringComparer.Ordinal)
    {
        "remarks", "log", "dns", "routing", "inbounds", "outbounds", "policy", "fakedns", "observatory",
        "burstObservatory",
    };

    private static readonly HashSet<string> SingboxConfigFields = new(StringComparer.Ordinal)
    {
        "log", "dns", "ntp", "inbounds", "outbounds", "endpoints", "route",
    };

    /// <summary>A whole core config rather than one server: it has both inbounds and outbounds.</summary>
    public static bool IsFullConfig(JsonObject? json) =>
        json?["inbounds"] is not null && json["outbounds"] is not null;

    /// <summary>
    /// Names the servers taken from one full config after the config's own <c>remarks</c> (or the
    /// subscription's name), as the config was shown before; with several servers, each gets its
    /// tag after the name.
    /// </summary>
    public static List<ProfileItem> NameServers(List<ProfileItem> servers, JsonObject config, string? subRemarks)
    {
        var name = config["remarks"] is JsonValue value && value.TryGetValue<string>(out var remarks) && remarks.IsNotEmpty()
            ? remarks.Trim()
            : subRemarks;
        if (name.IsNullOrEmpty())
        {
            return servers;
        }
        foreach (var server in servers)
        {
            // ResolveOutbound names a server "<protocol>_<tag>".
            var underscore = server.Remarks.IndexOf('_');
            var tag = underscore < 0 ? null : server.Remarks[(underscore + 1)..];
            server.Remarks = servers.Count == 1 || tag.IsNullOrEmpty() ? name! : $"{name} {tag}";
        }
        return servers;
    }

    /// <summary>
    /// A copy of a server outbound with only the fields that describe the server, or null when it
    /// is not a server SvoRay can use (freedom, blackhole, a local listener, an unknown type).
    /// </summary>
    public static JsonObject? SanitizeOutbound(JsonObject? outbound, ECoreType coreType)
    {
        if (outbound is null)
        {
            return null;
        }

        var (kindField, kinds, fields) = coreType == ECoreType.sing_box
            ? ("type", SingboxTypes, SingboxOutboundFields)
            : ("protocol", XrayProtocols, XrayOutboundFields);
        if (outbound[kindField] is not JsonValue kind || !kind.TryGetValue<string>(out var name) || !kinds.Contains(name))
        {
            return null;
        }

        var result = new JsonObject();
        foreach (var (key, value) in outbound)
        {
            if (fields.Contains(key))
            {
                result[key] = value?.DeepClone();
            }
        }
        if (coreType != ECoreType.sing_box)
        {
            NormalizeXraySettings(result);
        }
        StripFileFields(result);
        return result;
    }

    private static readonly Dictionary<string, (string Key, string[] Server, string[] User)> LegacyXrayFields =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["vless"] = ("vnext", ["address", "port"], ["id", "encryption", "flow", "level", "email", "reverse", "testpre", "testseed", "seed"]),
            ["vmess"] = ("vnext", ["address", "port"], ["id", "security", "level", "email", "experiments", "alterId"]),
            ["trojan"] = ("servers", ["address", "port", "password", "level", "email"], []),
            ["shadowsocks"] = ("servers", ["address", "port", "method", "password", "level", "email", "uot", "uotVersion", "ivCheck"], []),
            ["socks"] = ("servers", ["address", "port"], ["user", "pass", "level", "email"]),
            ["http"] = ("servers", ["address", "port", "headers"], ["user", "pass", "level", "email"]),
        };

    private static void NormalizeXraySettings(JsonObject outbound)
    {
        if (outbound["protocol"] is not JsonValue value || !value.TryGetValue<string>(out var protocol)
            || !LegacyXrayFields.TryGetValue(protocol, out var fields)
            || outbound["settings"] is not JsonObject settings
            || !settings.TryGetPropertyValue(fields.Key, out var legacy))
        {
            return;
        }

        // Xray 26.12.22 rejects even a null or empty legacy key. Never pick one of several entries.
        if (legacy is null or JsonArray { Count: 0 })
        {
            settings.Remove(fields.Key);
            return;
        }
        if (legacy is not JsonArray { Count: 1 } servers || servers[0] is not JsonObject server
            || server["users"] is not (null or JsonArray { Count: <= 1 }))
        {
            return;
        }

        if (server["users"] is JsonArray { Count: 1 } users)
        {
            if (users[0] is not JsonObject user)
            {
                return;
            }
            CopyMissing(user, fields.User);
        }
        CopyMissing(server, fields.Server);
        settings.Remove(fields.Key);

        void CopyMissing(JsonObject source, string[] keys)
        {
            foreach (var key in keys)
            {
                if (!settings.ContainsKey(key) && source.TryGetPropertyValue(key, out var field))
                {
                    settings[key] = field?.DeepClone();
                }
            }
        }
    }

    /// <summary>
    /// <see cref="SanitizeOutbound"/> for the text of a custom outbound file; null when it is not
    /// a JSON object or not a server. Placeholders such as <c>{{tag}}</c> are strings and survive.
    /// </summary>
    public static string? SanitizeOutboundText(string? text, ECoreType coreType)
    {
        var sanitized = SanitizeOutbound(Parse(text) as JsonObject, coreType);
        return sanitized is null ? null : JsonUtils.Serialize(sanitized);
    }

    /// <summary>
    /// A custom config with everything that reaches outside the tunnel taken out: logs go to the
    /// console only, management APIs and experimental features are dropped, every listener is on
    /// loopback, and no field names a local file. Null when the text is not a JSON object.
    /// </summary>
    public static string? SanitizeFullConfigText(string? text, ECoreType coreType)
    {
        if (Parse(text) is not JsonObject config)
        {
            return null;
        }
        return JsonUtils.Serialize(coreType == ECoreType.sing_box ? SanitizeSingboxConfig(config) : SanitizeXrayConfig(config));
    }

    private static JsonObject SanitizeXrayConfig(JsonObject config)
    {
        var result = Keep(config, XrayConfigFields);
        var log = new JsonObject();
        if (config["log"]?["loglevel"] is JsonValue level && level.TryGetValue<string>(out var levelText)
            && levelText is "debug" or "info" or "warning" or "error" or "none")
        {
            log["loglevel"] = levelText;
        }
        log["access"] = "none";
        result["log"] = log;

        foreach (var outbound in Objects(result["outbounds"]))
        {
            NormalizeXraySettings(outbound);
        }

        foreach (var inbound in Objects(result["inbounds"]))
        {
            if (!string.Equals(inbound["protocol"]?.ToString(), "tun", StringComparison.OrdinalIgnoreCase))
            {
                // Xray listens on every interface when no address is given.
                inbound["listen"] = OnLoopback(inbound["listen"]);
            }
        }
        StripFileFields(result);
        return result;
    }

    private static JsonObject SanitizeSingboxConfig(JsonObject config)
    {
        var result = Keep(config, SingboxConfigFields);
        var log = new JsonObject();
        if (config["log"]?["level"] is JsonValue level && level.TryGetValue<string>(out var levelText))
        {
            log["level"] = levelText;
        }
        if (config["log"]?["disabled"] is JsonValue disabled && disabled.TryGetValue<bool>(out var off))
        {
            log["disabled"] = off;
        }
        result["log"] = log;

        foreach (var inbound in Objects(result["inbounds"]))
        {
            if (!string.Equals(inbound["type"]?.ToString(), "tun", StringComparison.OrdinalIgnoreCase))
            {
                inbound["listen"] = OnLoopback(inbound["listen"]);
            }
        }
        if (result["endpoints"] is JsonArray endpoints)
        {
            // Tailscale keeps its state in a folder; a WireGuard endpoint with a port listens on
            // every interface.
            foreach (var endpoint in Objects(endpoints).ToList())
            {
                if (string.Equals(endpoint["type"]?.ToString(), "tailscale", StringComparison.OrdinalIgnoreCase))
                {
                    endpoints.Remove(endpoint);
                    continue;
                }
                endpoint.Remove("listen_port");
            }
        }
        StripFileFields(result);
        return result;
    }

    private static string OnLoopback(JsonNode? listen)
    {
        var text = listen is JsonValue value && value.TryGetValue<string>(out var s) ? s : null;
        return text is not null && IPAddress.TryParse(text, out var address) && IPAddress.IsLoopback(address)
            ? text
            : Global.Loopback;
    }

    private static JsonObject Keep(JsonObject source, HashSet<string> fields)
    {
        var result = new JsonObject();
        foreach (var (key, value) in source)
        {
            if (fields.Contains(key))
            {
                result[key] = value?.DeepClone();
            }
        }
        return result;
    }

    private static IEnumerable<JsonObject> Objects(JsonNode? node) =>
        node is JsonArray array ? array.OfType<JsonObject>() : [];

    /// <summary>Removes, at any depth, fields that name a local file or folder.</summary>
    private static void StripFileFields(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    if (IsFileField(key))
                    {
                        obj.Remove(key);
                    }
                    else
                    {
                        StripFileFields(obj[key]);
                    }
                }
                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    StripFileFields(item);
                }
                break;
        }
    }

    // certificateFile and keyFile in Xray; certificate_path, key_path, config_path and the like in sing-box.
    private static bool IsFileField(string key) =>
        FileFields.Contains(key)
        || key.EndsWith("_path", StringComparison.OrdinalIgnoreCase)
        || key.EndsWith("File", StringComparison.Ordinal);

    private static JsonNode? Parse(string? text)
    {
        if (text.IsNullOrEmpty())
        {
            return null;
        }
        try
        {
            return JsonNode.Parse(text!, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
