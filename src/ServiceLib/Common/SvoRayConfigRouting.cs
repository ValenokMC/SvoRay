namespace ServiceLib.Common;

/// <summary>
/// Routing rules inside a full Xray or sing-box config that a subscription sends as its body.
/// SvoRay runs only the servers of such a config (<see cref="SvoRayCoreJson"/>); the routing the
/// provider meant is kept by turning its rules into a <see cref="SvoRayServerRoutingProfile"/>,
/// the same as Happ's <c>routing</c> header, which then goes through the same checks.
/// </summary>
public static class SvoRayConfigRouting
{
    private static readonly HashSet<string> XrayRuleFields = new(StringComparer.Ordinal)
    {
        "type", "domain", "ip", "port", "network", "protocol", "outboundTag", "balancerTag", "ruleTag", "domainMatcher",
    };

    private static readonly HashSet<string> SingboxRuleFields = new(StringComparer.Ordinal)
    {
        "action", "outbound", "domain", "domain_suffix", "domain_keyword", "domain_regex", "geosite", "ip_cidr",
        "geoip", "ip_is_private", "port", "port_range", "network", "protocol", "method", "no_drop", "invert",
    };

    private static readonly string[] SingboxDomainFields = ["domain", "domain_suffix", "domain_keyword", "domain_regex", "geosite"];
    private static readonly string[] SingboxIpFields = ["ip_cidr", "geoip", "ip_is_private"];

    /// <summary>
    /// The routing of the first full config in <paramref name="body"/> that has usable rules, or
    /// null. Rules are kept only when every matcher in them can be expressed: dropping one
    /// matcher would make a rule wider than the provider wrote it.
    /// </summary>
    public static SvoRayServerRoutingProfile? FromConfigBody(string? body)
    {
        var text = body?.TrimStart();
        if (text.IsNullOrEmpty() || text![0] is not ('{' or '['))
        {
            return null;
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }

        var configs = root switch
        {
            JsonObject obj => [obj],
            JsonArray array => array.OfType<JsonObject>().ToList(),
            _ => new List<JsonObject>(),
        };
        foreach (var config in configs.Where(SvoRayCoreJson.IsFullConfig))
        {
            var dropped = new List<string>();
            var profile = Convert(config, dropped);
            if (dropped.Count > 0)
            {
                Logging.SaveLog($"SvoRay subscription routing: left out {string.Join("; ", dropped.Distinct())}");
            }
            if (profile.HasRules)
            {
                return profile;
            }
        }
        return null;
    }

    private static SvoRayServerRoutingProfile Convert(JsonObject config, List<string> dropped)
    {
        var outbounds = config["outbounds"] as JsonArray ?? [];
        var singbox = outbounds.OfType<JsonObject>().Any(o => o["type"] is not null && o["protocol"] is null);
        var profile = new SvoRayServerRoutingProfile
        {
            Name = config["remarks"] is JsonValue remarks && remarks.TryGetValue<string>(out var name) ? name : string.Empty,
        };

        if (singbox)
        {
            var actions = Actions(outbounds, "type", ECoreType.sing_box, kind => kind switch
            {
                "direct" => Global.DirectTag,
                "block" => Global.BlockTag,
                "selector" or "urltest" => Global.ProxyTag,
                _ => null,
            });
            foreach (var rule in Objects(config["route"]?["rules"]))
            {
                Add(profile, FromSingbox(rule, actions), rule, dropped);
            }
        }
        else
        {
            var actions = Actions(outbounds, "protocol", ECoreType.Xray, kind => kind switch
            {
                "freedom" => Global.DirectTag,
                "blackhole" => Global.BlockTag,
                _ => null,
            });
            foreach (var balancer in Objects(config["routing"]?["balancers"]))
            {
                if (Text(balancer["tag"]) is { } tag)
                {
                    actions.TryAdd(tag, Global.ProxyTag);
                }
            }
            profile.DomainStrategy = Text(config["routing"]?["domainStrategy"]);
            foreach (var rule in Objects(config["routing"]?["rules"]))
            {
                Add(profile, FromXray(rule, actions), rule, dropped);
            }
        }
        return profile;
    }

    private static void Add(SvoRayServerRoutingProfile profile, SvoRayServerRule? rule, JsonObject source, List<string> dropped)
    {
        if (rule is null)
        {
            dropped.Add(JsonUtils.Serialize(source, false));
            return;
        }
        profile.Rules.Add(rule);
    }

    /// <summary>Outbound tag to proxy, direct or block, from the outbounds of the config.</summary>
    private static Dictionary<string, string> Actions(JsonArray outbounds, string kindField, ECoreType coreType,
        Func<string, string?> local)
    {
        var actions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var outbound in outbounds.OfType<JsonObject>())
        {
            var tag = Text(outbound["tag"]);
            var kind = Text(outbound[kindField])?.ToLowerInvariant();
            if (tag is null || kind is null)
            {
                continue;
            }
            var action = local(kind) ?? (SvoRayCoreJson.SanitizeOutbound(outbound, coreType) is not null ? Global.ProxyTag : null);
            if (action is not null)
            {
                actions.TryAdd(tag, action);
            }
        }
        return actions;
    }

    private static SvoRayServerRule? FromXray(JsonObject rule, Dictionary<string, string> actions)
    {
        if (rule.Any(p => !XrayRuleFields.Contains(p.Key)))
        {
            return null;
        }
        var target = Text(rule["outboundTag"]) ?? Text(rule["balancerTag"]);
        if (target is null || !actions.TryGetValue(target, out var action))
        {
            return null;
        }

        var result = new SvoRayServerRule
        {
            Outbound = action,
            Domain = List(rule["domain"]),
            Ip = List(rule["ip"]),
            Port = rule["port"] is JsonValue port ? port.ToString() : null,
            Network = Text(rule["network"]),
            Protocol = List(rule["protocol"]),
        };
        return Expressible(result) ? result : null;
    }

    private static SvoRayServerRule? FromSingbox(JsonObject rule, Dictionary<string, string> actions)
    {
        if (rule.Any(p => !SingboxRuleFields.Contains(p.Key)) || rule["invert"]?.GetValueKind() == JsonValueKind.True)
        {
            return null;
        }

        string? action;
        switch (Text(rule["action"]) ?? "route")
        {
            case "route":
                var target = Text(rule["outbound"]);
                action = target is not null && actions.TryGetValue(target, out var a) ? a : null;
                break;
            case "reject":
                action = Global.BlockTag;
                break;
            default:
                action = null;
                break;
        }
        if (action is null)
        {
            return null;
        }

        var domain = new List<string>();
        domain.AddRange(List(rule["domain"]).Select(d => $"full:{d}"));
        domain.AddRange(List(rule["domain_suffix"]).Select(d => $"domain:{d.TrimStart('.')}"));
        domain.AddRange(List(rule["domain_keyword"]).Select(d => $"keyword:{d}"));
        domain.AddRange(List(rule["domain_regex"]).Select(d => $"regexp:{d}"));
        domain.AddRange(List(rule["geosite"]).Select(d => $"{Global.GeoSitePrefix}{d}"));

        var ip = new List<string>();
        ip.AddRange(List(rule["ip_cidr"]));
        ip.AddRange(List(rule["geoip"]).Select(d => $"{Global.GeoIPPrefix}{d}"));
        if (rule["ip_is_private"]?.GetValueKind() == JsonValueKind.True)
        {
            ip.Add($"{Global.GeoIPPrefix}private");
        }

        var ports = List(rule["port"]);
        foreach (var range in List(rule["port_range"]))
        {
            var parts = range.Split(':');
            if (parts.Length != 2)
            {
                return null;
            }
            ports.Add($"{(parts[0].Length == 0 ? "1" : parts[0])}-{(parts[1].Length == 0 ? "65535" : parts[1])}");
        }

        var result = new SvoRayServerRule
        {
            Outbound = action,
            Domain = domain,
            Ip = ip,
            Port = ports.Count > 0 ? string.Join(",", ports) : null,
            Network = List(rule["network"]) is { Count: > 0 } networks ? string.Join(",", networks.Order()) : null,
            Protocol = List(rule["protocol"]),
        };
        return Expressible(result) ? result : null;
    }

    /// <summary>
    /// Both cores match a rule only when its site and its address both match; SvoRay's rules
    /// treat sites and addresses as alternatives, so such a rule would be wider here.
    /// </summary>
    private static bool Expressible(SvoRayServerRule rule) =>
        rule.Domain.Count == 0 || rule.Ip.Count == 0;

    private static IEnumerable<JsonObject> Objects(JsonNode? node) =>
        node is JsonArray array ? array.OfType<JsonObject>() : [];

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && text.IsNotEmpty() ? text.Trim() : null;

    /// <summary>A string, a number or an array of them; sing-box accepts a single value for any list.</summary>
    private static List<string> List(JsonNode? node)
    {
        return node switch
        {
            JsonArray array => array.OfType<JsonValue>().Select(v => v.ToString().Trim()).Where(s => s.Length > 0).ToList(),
            JsonValue value when value.ToString().Trim() is { Length: > 0 } single => [single],
            _ => [],
        };
    }
}
