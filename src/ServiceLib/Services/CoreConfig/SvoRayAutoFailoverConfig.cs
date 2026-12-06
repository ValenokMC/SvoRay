namespace ServiceLib.Services.CoreConfig;

/// <summary>
/// Xray's part of <see cref="SvoRayAutoFailover"/>: standby outbounds, an observatory and a
/// <c>leastLoad</c> balancer that prefers the proxy. Applied to the finished config, so the
/// config without the failover is exactly the one generated before.
/// </summary>
public partial class CoreConfigV2rayService
{
    private string ApplySvoRayAutoFailover(string configJson)
    {
        // The final fragment wraps every "proxy" outbound in a freedom one; the standbys would
        // not get it, so such a config keeps the single server.
        if (!SvoRayAutoFailover.Applies(context) || _config.CoreBasicItem.EnableFinalFragment)
        {
            return configJson;
        }
        try
        {
            if (JsonNode.Parse(configJson) is not JsonObject root
                || root["outbounds"] is not JsonArray outbounds
                || root["routing"] is not JsonObject routing
                || routing["rules"] is not JsonArray rules
                || routing["balancers"] is JsonArray { Count: > 0 }
                || root["observatory"] is not null
                || root["burstObservatory"] is not null)
            {
                return configJson;
            }
            // The balancer's selector "proxy" matches by prefix: the proxy must be the only one.
            var proxies = outbounds.OfType<JsonObject>()
                .Where(o => ((string?)o["tag"])?.StartsWith(Global.ProxyTag, StringComparison.Ordinal) == true)
                .ToList();
            if (proxies is not [{ } proxy] || (string?)proxy["tag"] != Global.ProxyTag)
            {
                return configJson;
            }

            var standbys = SvoRayAutoFailover.Standbys(context.SwitchCandidates);
            var standbyOutbounds = new List<JsonObject>();
            for (var i = 0; i < standbys.Count; i++)
            {
                if (StandbyOutbound(standbys[i]) is not { } outbound)
                {
                    Logging.SaveLog($"{_tag}: auto failover left out, standby {i + 1} could not be generated");
                    return configJson;
                }
                outbound["tag"] = SvoRayAutoFailover.StandbyTag(i);
                standbyOutbounds.Add(outbound);
            }
            var at = outbounds.IndexOf(proxy) + 1;
            for (var i = 0; i < standbyOutbounds.Count; i++)
            {
                outbounds.Insert(at + i, standbyOutbounds[i]);
            }

            root["observatory"] = new JsonObject
            {
                ["subjectSelector"] = new JsonArray(Global.ProxyTag, SvoRayAutoFailover.StandbyPrefix),
                ["probeUrl"] = SvoRayAutoFailover.ProbeUrl(_config),
                ["probeInterval"] = SvoRayAutoFailover.ProbeIntervalText(context.IsMetered),
                ["enableConcurrency"] = true,
            };
            routing["balancers"] = new JsonArray(new JsonObject
            {
                ["tag"] = SvoRayAutoFailover.XrayBalancerTag,
                ["selector"] = new JsonArray(Global.ProxyTag, SvoRayAutoFailover.StandbyPrefix),
                // Nothing answers: the preferred server, as without the failover.
                ["fallbackTag"] = Global.ProxyTag,
                ["strategy"] = new JsonObject
                {
                    ["type"] = "leastLoad",
                    ["settings"] = new JsonObject
                    {
                        ["expected"] = 1,
                        ["costs"] = new JsonArray(new JsonObject
                        {
                            ["regexp"] = true,
                            ["match"] = "^" + SvoRayAutoFailover.StandbyPrefix,
                            ["value"] = SvoRayAutoFailover.XrayStandbyCost,
                        }),
                    },
                },
            });

            // Every rule that sent traffic to the proxy sends it to the balancer.
            foreach (var rule in rules.OfType<JsonObject>())
            {
                if ((string?)rule["outboundTag"] == Global.ProxyTag)
                {
                    rule.Remove("outboundTag");
                    rule["balancerTag"] = SvoRayAutoFailover.XrayBalancerTag;
                }
            }
            // Xray sends what no rule matched to its first outbound, the proxy itself: a last rule
            // sends it to the balancer instead (as v2rayN's own balancers do, see BuildFinalRule).
            var finalRule = new JsonObject { ["type"] = "field" };
            if ((string?)routing["domainStrategy"] == Global.IPIfNonMatch)
            {
                finalRule["ip"] = new JsonArray("0.0.0.0/0", "::/0");
            }
            else
            {
                finalRule["network"] = "tcp,udp";
            }
            finalRule["balancerTag"] = SvoRayAutoFailover.XrayBalancerTag;
            rules.Add(finalRule);

            return JsonUtils.Serialize(root);
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
            return configJson;
        }
    }

    /// <summary>
    /// The proxy outbound of a config generated for <paramref name="standby"/> alone: exactly what
    /// a switch to that server would put in place, with the same transport, fragment and binding.
    /// </summary>
    private JsonObject? StandbyOutbound(ProfileItem standby)
    {
        var result = new CoreConfigV2rayService(context with
        {
            Node = standby,
            SwitchCandidates = null,
            AutoFailover = false,
        }).GenerateClientConfigContent();
        if (result.Success != true
            || JsonNode.Parse(result.Data?.ToString() ?? string.Empty) is not JsonObject root
            || root["outbounds"] is not JsonArray outbounds)
        {
            return null;
        }
        var proxies = outbounds.OfType<JsonObject>().Where(o => (string?)o["tag"] == Global.ProxyTag).ToList();
        return proxies is [{ } proxy] ? (JsonObject)proxy.DeepClone() : null;
    }
}

/// <summary>
/// sing-box's part of <see cref="SvoRayAutoFailover"/>: an <c>urltest</c> group takes the proxy
/// tag, with the manual server selector first and a few servers as standbys. Applied to the
/// finished config, so the config without the failover is exactly the one generated before.
/// </summary>
public partial class CoreConfigSingboxService
{
    private string ApplySvoRayAutoFailover(string configJson)
    {
        if (!SvoRayAutoFailover.Applies(context))
        {
            return configJson;
        }
        try
        {
            if (JsonNode.Parse(configJson) is not JsonObject root || root["outbounds"] is not JsonArray outbounds)
            {
                return configJson;
            }
            var selector = outbounds.OfType<JsonObject>()
                .FirstOrDefault(o => (string?)o["tag"] == Global.ProxyTag && (string?)o["type"] == "selector");
            if (selector?["outbounds"] is not JsonArray members
                || outbounds.OfType<JsonObject>().Any(o => (string?)o["tag"] == SvoRayAutoFailover.SingboxSelectorTag))
            {
                return configJson;
            }
            var memberTags = members.Select(m => (string?)m).ToHashSet();
            var standbyTags = SvoRayAutoFailover.Standbys(context.SwitchCandidates)
                .Select((_, i) => ServerSwitchCandidates.OutboundTag(i))
                .ToList();
            if (standbyTags.Count == 0 || standbyTags.Any(t => !memberTags.Contains(t)))
            {
                return configJson;
            }

            selector["tag"] = SvoRayAutoFailover.SingboxSelectorTag;
            var groupMembers = new JsonArray(SvoRayAutoFailover.SingboxSelectorTag);
            foreach (var tag in standbyTags)
            {
                groupMembers.Add(tag);
            }
            outbounds.Insert(outbounds.IndexOf(selector), new JsonObject
            {
                ["type"] = "urltest",
                ["tag"] = Global.ProxyTag,
                ["outbounds"] = groupMembers,
                ["url"] = SvoRayAutoFailover.ProbeUrl(_config),
                ["interval"] = SvoRayAutoFailover.ProbeIntervalText(context.IsMetered),
                ["tolerance"] = SvoRayAutoFailover.SingboxTolerance,
                ["idle_timeout"] = SvoRayAutoFailover.SingboxIdleTimeout,
                // Moving away from a server that stopped answering: what still runs through the
                // new one is left alone; what ran through the old one is already broken.
                ["interrupt_exist_connections"] = false,
            });
            return JsonUtils.Serialize(root);
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
            return configJson;
        }
    }
}
