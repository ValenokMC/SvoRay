namespace ServiceLib.Services.CoreConfig;

public partial class CoreConfigV2rayService
{
    private void GenDns()
    {
        try
        {
            var item = context.RawDnsItem;
            if (item is { Enabled: true })
            {
                GenDnsCustom();

                if (_coreConfig.routing.domainStrategy != Global.IPIfNonMatch)
                {
                    return;
                }

                // DNS routing
                var dnsObj = JsonUtils.SerializeToNode(_coreConfig.dns);
                if (dnsObj == null)
                {
                    return;
                }

                dnsObj["tag"] = Global.DnsTag;
                _coreConfig.dns = JsonUtils.Deserialize<Dns4Ray>(JsonUtils.Serialize(dnsObj));
                _coreConfig.routing.rules.Add(new RulesItem4Ray
                {
                    type = "field",
                    inboundTag = [Global.DnsTag],
                    outboundTag = Global.ProxyTag,
                });
                return;
            }
            var simpleDnsItem = context.SimpleDnsItem;
            var dnsItem = _coreConfig.dns as Dns4Ray ?? new Dns4Ray();

            var strategy4Freedom = KillSwitchDomainStrategy(simpleDnsItem?.Strategy4Freedom);
            //Outbound Freedom domainStrategy
            if (strategy4Freedom.IsNotEmpty() && strategy4Freedom != Global.AsIs)
            {
                var outbound = _coreConfig.outbounds.FirstOrDefault(t => t is { protocol: "freedom", tag: Global.DirectTag });
                if (outbound != null)
                {
                    FillSockoptDomainStrategy(outbound, strategy4Freedom);
                }
            }

            var strategy4Proxy = simpleDnsItem?.Strategy4Proxy ?? Global.AsIs;
            //Outbound Proxy domainStrategy
            if (strategy4Proxy.IsNotEmpty() && strategy4Proxy != Global.AsIs)
            {
                var xraySupportConfigTypeNames = Global.XraySupportConfigType
                        .Select(x => x == EConfigType.Hysteria2 ? "hysteria" : Global.ProtocolTypes[x])
                        .ToHashSet();
                _coreConfig.outbounds
                    .Where(t => xraySupportConfigTypeNames.Contains(t.protocol))
                    .ToList()
                    .ForEach(outbound => outbound.targetStrategy = strategy4Proxy);
            }

            var strategy4DialProxy = KillSwitchDomainStrategy(simpleDnsItem?.Strategy4ProxyDial);
            //Outbound DialProxy domainStrategy
            if (strategy4DialProxy.IsNotEmpty() && strategy4DialProxy != Global.AsIs)
            {
                var xraySupportConfigTypeNames = Global.XraySupportConfigType
                        .Select(x => x == EConfigType.Hysteria2 ? "hysteria" : Global.ProtocolTypes[x])
                        .ToHashSet();
                _coreConfig.outbounds
                    .Where(t => xraySupportConfigTypeNames.Contains(t.protocol))
                    .ToList()
                    .ForEach(outbound =>
                    {
                        FillSockoptDomainStrategy(outbound, strategy4DialProxy);
                    });
            }

            FillDnsServers(dnsItem);
            FillDnsHosts(dnsItem);

            dnsItem.serveStale = simpleDnsItem?.ServeStale is true ? true : null;
            dnsItem.enableParallelQuery = simpleDnsItem?.ParallelQuery is true ? true : null;

            if (simpleDnsItem.BlockAAAAQuery == true || SvoRayTunIPv6.HideAddresses(context))
            {
                dnsItem.queryStrategy = "UseIPv4";
            }

            // DNS routing
            var directDnsTags = dnsItem.servers
                .Select(server =>
                {
                    var tagNode = (server as JsonObject)?["tag"];
                    return tagNode is JsonValue value && value.TryGetValue<string>(out var tag) ? tag : null;
                })
                .Where(tag => tag is not null && tag.StartsWith(Global.DirectDnsTag, StringComparison.Ordinal))
                .Select(tag => tag!)
                .ToList();
            // Both rules go first. Xray takes the first rule that matches, and the routing already
            // ends with a catch-all ("port 0-65535 -> proxy"): appended after it, they never
            // applied, so a "direct" DNS query went to the proxy. When the core resolves its own
            // server's name (the kill switch makes it do so), that query needs the proxy, and the
            // proxy needs the answer - the tunnel never came up. They match only the DNS module's
            // own queries, so nothing else is affected by their place.
            var finalRule = BuildFinalRule();
            dnsItem.tag = Global.DnsTag;
            _coreConfig.routing.rules.Insert(0, new()
            {
                type = "field",
                inboundTag = [Global.DnsTag],
                outboundTag = finalRule.outboundTag,
                balancerTag = finalRule.balancerTag,
            });
            if (directDnsTags.Count > 0)
            {
                _coreConfig.routing.rules.Insert(0, new()
                {
                    type = "field",
                    inboundTag = directDnsTags,
                    outboundTag = Global.DirectTag,
                });
            }

            _coreConfig.dns = dnsItem;
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
        }
    }

    private void GenFakeDns()
    {
        var fakeipRange = _config.SimpleDNSItem.FakeIPRange.IsNullOrEmpty() ? Global.FakeIPRanges.First() : _config.SimpleDNSItem.FakeIPRange;
        var poolSize = 65535L;
        try
        {
            var fakeipNetwork = IPNetwork2.Parse(fakeipRange);
            var totalIPs = fakeipNetwork.Total;
            // see https://github.com/XTLS/Xray-core/blob/6e3322d219140a025285ded1114fe17a5edb74d8/app/dns/fakedns/fake.go#L88
            // if math.Log2(float64(lruSize)) >= float64(rooms) { return errors.New("LRU size is bigger than subnet size").AtError() }
            totalIPs -= 1;
            if (totalIPs > 0)
            {
                poolSize = (totalIPs >= long.MaxValue) ? long.MaxValue : (long)totalIPs;
            }
        }
        catch
        {
            // Ignore
        }
        _coreConfig.fakedns = new()
        {
            ipPool = fakeipRange,
            poolSize = poolSize,
        };
    }

    private void FillDnsServers(Dns4Ray dnsItem)
    {
        var simpleDNSItem = context.SimpleDnsItem;

        var directDNSAddress = ParseDnsAddresses(simpleDNSItem?.DirectDNS, Global.DomainDirectDNSAddress.First());
        var remoteDNSAddress = ParseDnsAddresses(simpleDNSItem?.RemoteDNS, Global.DomainRemoteDNSAddress.First());

        var directDomainList = new HashSet<string>();
        var directGeositeList = new HashSet<string>();
        var proxyDomainList = new HashSet<string>();
        var proxyGeositeList = new HashSet<string>();
        var expectedDomainList = new HashSet<string>();
        var expectedIPs = new HashSet<string>();
        var regionName = string.Empty;

        var bootstrapDNSAddress = ParseDnsAddresses(simpleDNSItem?.BootstrapDNS, Global.DomainPureIPDNSAddress.First());
        var dnsServerDomains = new HashSet<string>();

        foreach (var dns in directDNSAddress)
        {
            var (domain, _, _, _) = Utils.ParseUrl(dns);
            if (domain == "localhost")
            {
                continue;
            }
            if (Utils.IsDomain(domain))
            {
                dnsServerDomains.Add($"full:{domain}");
            }
        }
        foreach (var dns in remoteDNSAddress)
        {
            var (domain, _, _, _) = Utils.ParseUrl(dns);
            if (domain == "localhost")
            {
                continue;
            }
            if (Utils.IsDomain(domain))
            {
                dnsServerDomains.Add($"full:{domain}");
            }
        }

        if (!string.IsNullOrEmpty(simpleDNSItem?.DirectExpectedIPs))
        {
            expectedIPs = (Utils.String2List(simpleDNSItem.DirectExpectedIPs) ?? [])
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .ToHashSet();

            foreach (var region in from ip in expectedIPs
                                   where ip.StartsWith(Global.GeoIPPrefix, StringComparison.OrdinalIgnoreCase)
                                   select ip[Global.GeoIPPrefix.Length..]
                                   into region
                                   where !string.IsNullOrEmpty(region)
                                   select region)
            {
                regionName = region;
            }
        }

        var routing = context.RoutingItem;
        List<RulesItem>? rules = null;
        rules = JsonUtils.Deserialize<List<RulesItem>>(routing?.RuleSet) ?? [];
        foreach (var item in rules)
        {
            if (!item.Enabled || item.Domain is null || item.Domain.Count == 0)
            {
                continue;
            }

            if (item.RuleType == ERuleType.Routing)
            {
                continue;
            }

            foreach (var domain in item.Domain)
            {
                if (domain.StartsWith('#'))
                {
                    continue;
                }

                var normalizedDomain = domain.Replace(Global.RoutingRuleComma, ",");

                if (item.OutboundTag == Global.DirectTag)
                {
                    if (normalizedDomain.StartsWith(Global.GeoSitePrefix) || normalizedDomain.StartsWith("ext:"))
                    {
                        var isExpectedDomain = !regionName.IsNullOrEmpty()
                            && (normalizedDomain.EndsWith($"-{regionName}")
                            || normalizedDomain.EndsWith($"@{regionName}")
                            || normalizedDomain == Global.GeoSitePrefix + regionName);
                        var targetList = isExpectedDomain ? expectedDomainList : directGeositeList;
                        targetList.Add(normalizedDomain);
                    }
                    else
                    {
                        directDomainList.Add(normalizedDomain);
                    }
                }
                else if (item.OutboundTag != Global.BlockTag)
                {
                    if (normalizedDomain.StartsWith(Global.GeoSitePrefix) || normalizedDomain.StartsWith("ext:"))
                    {
                        proxyGeositeList.Add(normalizedDomain);
                    }
                    else
                    {
                        proxyDomainList.Add(normalizedDomain);
                    }
                }
            }
        }

        dnsItem.servers ??= [];

        // Local names go to the router's DNS, from the core (the "direct-dns" tag routes direct).
        if (SvoRayLocalNames.LocalNamesServer is { } localServer)
        {
            var localNames = new DnsServer4Ray
            {
                address = localServer.ToString(),
                tag = $"{Global.DirectDnsTag}-local",
                skipFallback = true,
                domains =
                [
                    .. SvoRayLocalNames.Suffixes.Select(suffix => $"domain:{suffix}"),
                    $"regexp:{SvoRayLocalNames.SingleLabelRegex}",
                ],
            };
            dnsItem.servers.Add(JsonUtils.SerializeToNode(localNames,
                new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull }));
        }

        var directDnsTagIndex = 1;

        if (dnsServerDomains.Count > 0)
        {
            AddDnsServers(bootstrapDNSAddress, dnsServerDomains);
        }
        if (context.ProtectDomainList.Count > 0)
        {
            AddDnsServers(directDNSAddress, context.ProtectDomainList, true);
        }

        if (simpleDNSItem.FakeIP == true)
        {
            var fakeIPMatchDomain = new HashSet<string>(proxyDomainList);
            fakeIPMatchDomain.UnionWith(proxyGeositeList);
            if (simpleDNSItem.GlobalFakeIp != false)
            {
                fakeIPMatchDomain.UnionWith(directDomainList);
                fakeIPMatchDomain.UnionWith(directGeositeList);
                fakeIPMatchDomain.UnionWith(expectedDomainList);
            }
            if (fakeIPMatchDomain.Count > 0)
            {
                GenFakeDns();
                AddDnsServers(["fakedns"], fakeIPMatchDomain);
            }
        }

        AddDnsServers(remoteDNSAddress, proxyDomainList);
        AddDnsServers(directDNSAddress, directDomainList, true);
        AddDnsServers(remoteDNSAddress, proxyGeositeList);
        AddDnsServers(directDNSAddress, directGeositeList, true);
        AddDnsServers(directDNSAddress, expectedDomainList, true, expectedIPs);

        var useDirectDns = false;

        if (rules?.LastOrDefault() is { OutboundTag: Global.DirectTag } lastRule)
        {
            var noDomain = lastRule.Domain == null || lastRule.Domain.Count == 0;
            var noProcess = lastRule.Process == null || lastRule.Process.Count == 0;
            var isAnyIp = lastRule.Ip == null || lastRule.Ip.Count == 0 || lastRule.Ip.Contains("0.0.0.0/0");
            var isAnyPort = string.IsNullOrEmpty(lastRule.Port) || lastRule.Port == "0-65535";
            var isAnyNetwork = string.IsNullOrEmpty(lastRule.Network) || lastRule.Network == "tcp,udp";
            useDirectDns = noDomain && noProcess && isAnyIp && isAnyPort && isAnyNetwork;
        }

        if (!useDirectDns)
        {
            dnsItem.servers.AddRange(remoteDNSAddress);
        }
        else
        {
            foreach (var dns in directDNSAddress)
            {
                var dnsServer = CreateDnsServer(dns, []);
                dnsServer.tag = $"{Global.DirectDnsTag}-{directDnsTagIndex++}";
                dnsServer.skipFallback = false;
                dnsItem.servers.Add(JsonUtils.SerializeToNode(dnsServer,
                    new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull }));
            }
        }
        return;

        static List<string> ParseDnsAddresses(string? dnsInput, string defaultAddress)
        {
            var addresses = (Utils.String2List(dnsInput) ?? [])
                .Select(addr => addr.Trim())
                .Where(addr => !string.IsNullOrEmpty(addr))
                .Select(addr => addr.StartsWith("dhcp", StringComparison.OrdinalIgnoreCase) ? "localhost" : addr)
                .Distinct()
                .ToList() ?? [defaultAddress];
            return addresses.Count > 0 ? addresses : new List<string> { defaultAddress };
        }

        static DnsServer4Ray CreateDnsServer(string dnsAddress, HashSet<string> domains, HashSet<string>? expectedIPs = null)
        {
            var (domain, scheme, port, path) = Utils.ParseUrl(dnsAddress);
            var domainFinal = dnsAddress;
            int? portFinal = null;
            if (scheme.IsNullOrEmpty() || scheme.StartsWith("udp", StringComparison.OrdinalIgnoreCase))
            {
                domainFinal = domain;
                portFinal = port > 0 ? port : null;
            }
            else if (scheme.StartsWith("tcp", StringComparison.OrdinalIgnoreCase))
            {
                domainFinal = scheme + "://" + domain;
                portFinal = port > 0 ? port : null;
            }
            var dnsServer = new DnsServer4Ray
            {
                address = domainFinal,
                port = portFinal,
                skipFallback = true,
                domains = domains.Count > 0 ? domains.ToList() : null,
                expectedIPs = expectedIPs?.Count > 0 ? expectedIPs.ToList() : null
            };
            return dnsServer;
        }

        void AddDnsServers(List<string> dnsAddresses, HashSet<string> domains, bool isDirectDns = false, HashSet<string>? expectedIPs = null)
        {
            if (domains.Count <= 0)
            {
                return;
            }
            foreach (var dnsAddress in dnsAddresses)
            {
                var dnsServer = CreateDnsServer(dnsAddress, domains, expectedIPs);
                if (isDirectDns)
                {
                    dnsServer.tag = $"{Global.DirectDnsTag}-{directDnsTagIndex++}";
                }
                var dnsServerNode = JsonUtils.SerializeToNode(dnsServer,
                    new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });
                dnsItem.servers.Add(dnsServerNode);
            }
        }
    }

    private void FillDnsHosts(Dns4Ray dnsItem)
    {
        var simpleDNSItem = context.SimpleDnsItem;
        var serverHosts = SvoRayServerAddresses.HostsFor(context.ProtectDomainList);
        if (simpleDNSItem.AddCommonHosts == false && simpleDNSItem.UseSystemHosts == false
            && simpleDNSItem.Hosts.IsNullOrEmpty() && serverHosts.Count == 0)
        {
            return;
        }
        dnsItem.hosts ??= new Dictionary<string, object>();
        if (simpleDNSItem.AddCommonHosts == true)
        {
            dnsItem.hosts = Global.PredefinedHosts.ToDictionary(
                kvp => kvp.Key,
                kvp => (object)kvp.Value
            );
        }

        if (simpleDNSItem.UseSystemHosts == true)
        {
            var systemHosts = Utils.GetSystemHosts();
            var normalHost = dnsItem.hosts;

            if (normalHost != null && systemHosts?.Count > 0)
            {
                foreach (var host in systemHosts)
                {
                    normalHost.TryAdd(host.Key, new List<string> { host.Value });
                }
            }
        }

        foreach (var kvp in Utils.ParseHostsToDictionary(simpleDNSItem.Hosts))
        {
            dnsItem.hosts[kvp.Key] = kvp.Value;
        }

        // Last, so nothing overrides the addresses the kill switch permits.
        foreach (var kvp in serverHosts)
        {
            dnsItem.hosts[kvp.Key] = kvp.Value;
        }
    }

    private void GenDnsCustom()
    {
        try
        {
            var item = context.RawDnsItem;
            var customDNS = context.IsTunEnabled ? item?.TunDNS : item?.NormalDNS;
            var domainStrategy4Freedom = item?.DomainStrategy4Freedom;
            if (customDNS.IsNullOrEmpty())
            {
                customDNS = EmbedUtils.GetEmbedText(Global.DNSV2rayNormalFileName);
            }

            //Outbound Freedom domainStrategy
            if (domainStrategy4Freedom.IsNotEmpty())
            {
                var outbound = _coreConfig.outbounds.FirstOrDefault(t => t is { protocol: "freedom", tag: Global.DirectTag });
                if (outbound != null)
                {
                    outbound.streamSettings ??= new();
                    outbound.streamSettings.sockopt ??= new();
                    outbound.streamSettings.sockopt.domainStrategy = domainStrategy4Freedom;
                }
            }

            var obj = JsonUtils.ParseJson(customDNS);
            if (obj is null)
            {
                List<string> servers = [];
                var arrDNS = customDNS.Split(',');
                foreach (var str in arrDNS)
                {
                    servers.Add(str);
                }
                obj = JsonUtils.ParseJson("{}");
                obj["servers"] = JsonUtils.SerializeToNode(servers);
            }

            // Append to dns settings
            if (item.UseSystemHosts)
            {
                var systemHosts = Utils.GetSystemHosts();
                if (systemHosts.Count > 0)
                {
                    var normalHost1 = obj["hosts"];
                    if (normalHost1 != null)
                    {
                        foreach (var host in systemHosts)
                        {
                            if (normalHost1[host.Key] != null)
                            {
                                continue;
                            }

                            normalHost1[host.Key] = host.Value;
                        }
                    }
                }
            }
            var normalHost = obj["hosts"];
            if (normalHost != null)
            {
                foreach (var hostProp in normalHost.AsObject().ToList())
                {
                    if (hostProp.Value is JsonValue value && value.TryGetValue<string>(out var ip))
                    {
                        normalHost[hostProp.Key] = new JsonArray(ip);
                    }
                }
            }

            FillDnsDomainsCustom(obj);

            _coreConfig.dns = obj;
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
        }
    }

    private void FillDnsDomainsCustom(JsonNode dns)
    {
        var servers = dns["servers"];
        if (servers == null)
        {
            return;
        }

        var domainList = context.ProtectDomainList;
        if (domainList.Count <= 0)
        {
            return;
        }

        var dnsItem = context.RawDnsItem;
        var dnsServer = new DnsServer4Ray()
        {
            address = string.IsNullOrEmpty(dnsItem?.DomainDNSAddress) ? Global.DomainPureIPDNSAddress.FirstOrDefault() : dnsItem?.DomainDNSAddress,
            skipFallback = true,
            domains = domainList.ToList(),
        };
        servers.AsArray().Add(JsonUtils.SerializeToNode(dnsServer));
    }

    /// <summary>
    /// With "AsIs" Xray hands a domain to Windows, whose DNS Client service sends the query. The
    /// kill switch blocks DNS outside the VPN from every program but the cores, so once Windows'
    /// cache expires the core can no longer find its own server and the tunnel dies. With the kill
    /// switch on, the core resolves through its own DNS instead: the server's domain is in the
    /// direct DNS rules, so the query leaves from the core, which the kill switch lets through.
    /// A strategy the user chose stays as it is.
    /// </summary>
    private string KillSwitchDomainStrategy(string? userStrategy)
    {
        var strategy = userStrategy.IsNullOrEmpty() ? Global.AsIs : userStrategy!;
        return _config.SvoRayItem?.KillSwitch == true && strategy == Global.AsIs
            ? Global.KillSwitchDomainStrategy
            : strategy;
    }

    private void FillSockoptDomainStrategy(Outbounds4Ray outbound, string? domainStrategy, bool skipHappyEyeballs = false)
    {
        if (domainStrategy.IsNullOrEmpty())
        {
            return;
        }
        outbound.streamSettings ??= new();
        outbound.streamSettings.sockopt ??= new();
        var sockopt = outbound.streamSettings.sockopt;
        sockopt.domainStrategy = domainStrategy;

        if (skipHappyEyeballs || _config.SimpleDNSItem.EnableHappyEyeballs != true)
        {
            return;
        }
        var happyEyeballsItem = _config.HappyEyeballs4RayItem;
        sockopt.happyEyeballs ??= new();
        var happyEyeballs = sockopt.happyEyeballs;
        happyEyeballs.tryDelayMs = happyEyeballsItem.TryDelayMs;
        happyEyeballs.prioritizeIPv6 = happyEyeballsItem.PrioritizeIPv6;
        happyEyeballs.interleave = happyEyeballsItem.Interleave;
        happyEyeballs.maxConcurrentTry = happyEyeballsItem.MaxConcurrentTry;
    }
}
