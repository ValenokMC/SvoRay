namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The whole path from what a subscription sends to the config a core runs, in TUN and in proxy
/// mode, for both cores: a Happ routing profile, a full Xray or sing-box config (its server and
/// its routing), and game mode on top. Guards the behaviour the subscription and routing changes
/// must keep.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayRoutingRegressionTests
{
    private const string GameFolder = "C:/Games/Library/";

    /// <summary>A Happ profile as a panel sends it in the <c>routing</c> header.</summary>
    private const string HappProfileJson = """
        {"Name":"Provider","RouteOrder":"block-proxy-direct",
         "BlockSites":["domain:ads.example"],"BlockIp":[],
         "ProxySites":["domain:video.example"],"ProxyIp":["198.51.100.0/24"],
         "DirectSites":["domain:bank.example","full:shop.example.ru"],"DirectIp":["203.0.113.0/24","geoip:private"]}
        """;

    private const string XrayFullConfig = """
        {
          "remarks": "Provider NL",
          "log": { "loglevel": "warning" },
          "inbounds": [ { "tag": "socks", "listen": "0.0.0.0", "port": 10808, "protocol": "socks" } ],
          "outbounds": [
            { "tag": "proxy", "protocol": "vless",
              "settings": { "vnext": [ { "address": "203.0.113.10", "port": 443,
                "users": [ { "id": "11111111-2222-3333-4444-555555555555", "encryption": "none" } ] } ] },
              "streamSettings": { "network": "tcp", "security": "tls", "tlsSettings": { "serverName": "example.com" },
                "sockopt": { "dialerProxy": "fragment" } } },
            { "tag": "fragment", "protocol": "freedom",
              "settings": { "fragment": { "packets": "tlshello", "length": "100-200", "interval": "10-20" } } },
            { "tag": "direct", "protocol": "freedom" },
            { "tag": "block", "protocol": "blackhole" }
          ],
          "routing": {
            "domainStrategy": "IPIfNonMatch",
            "rules": [
              { "type": "field", "domain": ["domain:ads.example"], "outboundTag": "block" },
              { "type": "field", "protocol": ["bittorrent"], "outboundTag": "block" },
              { "type": "field", "network": "udp", "port": "443", "outboundTag": "block" },
              { "type": "field", "domain": ["domain:bank.example", "full:shop.example.ru"], "outboundTag": "direct" },
              { "type": "field", "ip": ["203.0.113.0/24"], "outboundTag": "direct" },
              { "type": "field", "ip": ["0.0.0.0/0"], "outboundTag": "direct" },
              { "type": "field", "domain": ["domain:video.example"], "outboundTag": "proxy" }
            ]
          }
        }
        """;

    private const string SingboxFullConfig = """
        {
          "log": { "level": "info" },
          "inbounds": [ { "type": "mixed", "tag": "mixed-in", "listen": "0.0.0.0", "listen_port": 2080 } ],
          "outbounds": [
            { "type": "trojan", "tag": "proxy", "server": "203.0.113.20", "server_port": 443, "password": "secret",
              "detour": "fragment-out", "tls": { "enabled": true, "server_name": "example.com" } },
            { "type": "direct", "tag": "fragment-out" },
            { "type": "direct", "tag": "direct" },
            { "type": "block", "tag": "block" }
          ],
          "route": {
            "rules": [
              { "domain_suffix": ["ads.example"], "action": "reject" },
              { "protocol": ["bittorrent"], "action": "reject" },
              { "network": ["udp"], "port": [443], "action": "reject" },
              { "domain_suffix": ["bank.example"], "domain": ["shop.example.ru"], "outbound": "direct" },
              { "ip_cidr": ["203.0.113.0/24"], "outbound": "direct" },
              { "ip_cidr": ["0.0.0.0/0", "::/0"], "outbound": "direct" },
              { "domain_suffix": ["video.example"], "outbound": "proxy" }
            ],
            "final": "proxy"
          }
        }
        """;

    public static IEnumerable<(ECoreType Core, bool Tun)> CoresAndModes() =>
    [
        (ECoreType.Xray, false),
        (ECoreType.Xray, true),
        (ECoreType.sing_box, false),
        (ECoreType.sing_box, true),
    ];

    private static SvoRayItem Settings(bool tun, bool gameMode = true) => new()
    {
        Mode = tun ? ESvoRayMode.Tun : ESvoRayMode.Proxy,
        GameMode = gameMode,
        RuleDomains = ["mine.example"],
    };

    private static SvoRayRoutingInputs Inputs(SvoRayServerRoutingProfile? profile) => new()
    {
        ServerProfile = profile,
        GeoSiteTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        GeoIpTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "private" },
        GameFolders = [GameFolder],
    };

    private static string HappHeader() =>
        "happ://routing/onadd/" + Convert.ToBase64String(Encoding.UTF8.GetBytes(HappProfileJson));

    private static (Config Config, CoreConfigContext Context) Prepare(ProfileItem node, ECoreType core, bool tun,
        List<RulesItem> rules)
    {
        var config = CoreConfigTestFactory.CreateConfig(core);
        config.TunModeItem.EnableTun = tun;
        config.TunModeItem.Mtu = 1500;
        config.TunModeItem.Stack = "gvisor";
        config.SvoRayItem = Settings(tun);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        node.CoreType = core;
        var context = CoreConfigTestFactory.CreateContext(config, node, core);
        context.RoutingItem.RuleSet = JsonUtils.Serialize(rules, false);
        return (config, context);
    }

    private static JsonObject Generate(CoreConfigContext context, ECoreType core)
    {
        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue(result.Msg);
        return (JsonNode.Parse(result.Data!.ToString()!) as JsonObject)!;
    }

    private static List<JsonObject> Rules(JsonObject config, ECoreType core) =>
        (core == ECoreType.Xray ? config["routing"]!["rules"] : config["route"]!["rules"])!
        .AsArray().OfType<JsonObject>().ToList();

    private static List<string> Strings(JsonNode? node) => node switch
    {
        JsonArray array => array.Select(item => item!.ToString()).ToList(),
        JsonValue value => [value.ToString()],
        _ => [],
    };

    /// <summary>Where traffic of the rule goes: proxy, direct or block (sing-box rejects by action).</summary>
    private static string? Target(JsonObject rule, ECoreType core) => core == ECoreType.Xray
        ? rule["outboundTag"]?.ToString()
        : rule["action"]?.ToString() == "reject" ? Global.BlockTag : rule["outbound"]?.ToString();

    /// <summary>Index of the first rule that sends the site to the target, or -1.</summary>
    private static int SiteRule(List<JsonObject> rules, ECoreType core, string target, string xraySite, string singboxField, string singboxValue)
    {
        return rules.FindIndex(rule => Target(rule, core) == target
            && (core == ECoreType.Xray
                ? Strings(rule["domain"]).Contains(xraySite)
                : Strings(rule[singboxField]).Contains(singboxValue)));
    }

    private static int IpRule(List<JsonObject> rules, ECoreType core, string target, string cidr)
    {
        return rules.FindIndex(rule => Target(rule, core) == target
            && Strings(core == ECoreType.Xray ? rule["ip"] : rule["ip_cidr"]).Contains(cidr));
    }

    private static void AssertModeInbounds(JsonObject config, ECoreType core, bool tun)
    {
        var kindField = core == ECoreType.Xray ? "protocol" : "type";
        var inbounds = config["inbounds"]!.AsArray().OfType<JsonObject>().ToList();
        inbounds.Count(i => i[kindField]?.ToString() == "tun").Should().Be(tun ? 1 : 0);
        // The local proxy port is there in both modes and only on this computer.
        var local = inbounds.Where(i => i[kindField]?.ToString() != "tun").ToList();
        local.Should().NotBeEmpty();
        foreach (var inbound in local)
        {
            IPAddress.IsLoopback(IPAddress.Parse(inbound["listen"]!.ToString())).Should().BeTrue(inbound.ToJsonString());
        }
    }

    private static void AssertGameRule(List<JsonObject> rules, ECoreType core, bool tun)
    {
        var games = rules.FindIndex(rule => Target(rule, core) == Global.DirectTag
            && (core == ECoreType.Xray
                ? Strings(rule["process"]).Contains(GameFolder)
                : Strings(rule["process_path_regex"]).Count > 0));
        if (!tun)
        {
            // Game mode does nothing in proxy mode.
            games.Should().Be(-1);
            return;
        }
        games.Should().BeGreaterThanOrEqualTo(0);
        // Before every rule of the user and of the server.
        var mine = SiteRule(rules, core, Global.DirectTag, "domain:mine.example", "domain_suffix", "mine.example");
        mine.Should().BeGreaterThan(games);
    }

    /// <summary>
    /// Happ's routing header reaches both cores in both modes: block, proxy and direct in the
    /// server's order after the user's own list, with game mode first in TUN.
    /// </summary>
    [Test]
    [MethodDataSource(nameof(CoresAndModes))]
    public void HappProfile_ShouldReachTheCoreInEveryMode(ECoreType core, bool tun)
    {
        var stored = SvoRayServerRouting.FromSubscription(HappHeader(), null, "vless://not-json");
        var profile = SvoRayServerRouting.Parse(stored);
        profile.Should().NotBeNull();
        profile!.Dropped.Should().BeEmpty("a usual Happ profile loses nothing to the width check");

        var node = core == ECoreType.Xray
            ? CoreConfigTestFactory.CreateVmessNode(core)
            : CoreConfigTestFactory.CreateSocksNode(core);
        var (_, context) = Prepare(node, core, tun, SvoRayRoutingHandler.BuildRules(Settings(tun), Inputs(profile)));

        var config = Generate(context, core);

        AssertModeInbounds(config, core, tun);
        var rules = Rules(config, core);
        var block = SiteRule(rules, core, Global.BlockTag, "domain:ads.example", "domain_suffix", "ads.example");
        var proxy = SiteRule(rules, core, Global.ProxyTag, "domain:video.example", "domain_suffix", "video.example");
        var direct = SiteRule(rules, core, Global.DirectTag, "domain:bank.example", "domain_suffix", "bank.example");
        var full = SiteRule(rules, core, Global.DirectTag, "full:shop.example.ru", "domain", "shop.example.ru");
        block.Should().BeGreaterThanOrEqualTo(0);
        proxy.Should().BeGreaterThan(block, "the server asked for block, then proxy, then direct");
        direct.Should().BeGreaterThan(proxy);
        full.Should().BeGreaterThanOrEqualTo(0);
        IpRule(rules, core, Global.DirectTag, "203.0.113.0/24").Should().BeGreaterThanOrEqualTo(0);
        IpRule(rules, core, Global.ProxyTag, "198.51.100.0/24").Should().BeGreaterThanOrEqualTo(0);
        AssertGameRule(rules, core, tun);
    }

    /// <summary>
    /// A subscription that sends a whole config: the server is kept (only its server fields, no
    /// dangling chain to the provider's own fragment outbound) and the config's routing applies
    /// like a Happ profile, in both modes and for both cores.
    /// </summary>
    [Test]
    [MethodDataSource(nameof(CoresAndModes))]
    public async Task FullConfigSubscription_ShouldKeepItsServerAndItsRouting(ECoreType core, bool tun)
    {
        var body = core == ECoreType.Xray ? XrayFullConfig : SingboxFullConfig;
        var serverAddress = core == ECoreType.Xray ? "203.0.113.10" : "203.0.113.20";
        var setup = CoreConfigTestFactory.CreateConfig(core);
        CoreConfigTestFactory.BindAppManagerConfig(setup);
        SQLiteHelper.Instance.CreateTable<SubItem>();
        SQLiteHelper.Instance.CreateTable<ProfileItem>();
        var subId = $"sub-{Guid.NewGuid():N}";
        await SQLiteHelper.Instance.ReplaceAsync(new SubItem { Id = subId, Remarks = "sub", Url = "https://example.com/sub" });

        (await ConfigHandler.AddBatchServers(setup, body, subId, true)).Should().Be(1);
        var server = (await AppManager.Instance.ProfileItems(subId) ?? []).Should().ContainSingle().Subject;
        server.ConfigType.Should().Be(EConfigType.Outbound);
        server.Remarks.Should().Be(core == ECoreType.Xray ? "Provider NL" : "sub");

        var profile = SvoRayServerRouting.Parse(SvoRayServerRouting.FromSubscription(null, null, body));
        profile.Should().NotBeNull();
        profile!.Rules.SelectMany(r => r.Ip).Should().NotContain("0.0.0.0/0", "the whole internet direct is never taken");
        SvoRayServerRouting.FromConfig(SvoRayConfigRouting.FromConfigBody(body))!.Dropped
            .Should().Contain(d => d.Contains("0.0.0.0/0"), "the log says what was left out");

        var (_, context) = Prepare(server, core, tun, SvoRayRoutingHandler.BuildRules(Settings(tun), Inputs(profile)));
        var (_, validation) = await CoreConfigContextBuilder.ResolveNodeAsync(context, server, false);
        validation.Success.Should().BeTrue(string.Join("; ", validation.Errors));

        var config = Generate(context, core);

        AssertModeInbounds(config, core, tun);
        var outbounds = config["outbounds"]!.AsArray().OfType<JsonObject>().ToList();
        var proxyOutbound = outbounds.Single(o => o["tag"]?.ToString() == Global.ProxyTag);
        proxyOutbound.ToJsonString().Should().Contain(serverAddress);
        var tags = outbounds.Select(o => o["tag"]?.ToString())
            .Concat((config["endpoints"] as JsonArray ?? []).OfType<JsonObject>().Select(e => e["tag"]?.ToString()))
            .ToHashSet();
        foreach (var outbound in outbounds)
        {
            var chain = core == ECoreType.Xray
                ? outbound["streamSettings"]?["sockopt"]?["dialerProxy"]?.ToString()
                : outbound["detour"]?.ToString();
            if (chain is not null)
            {
                tags.Should().Contain(chain, $"{outbound["tag"]} must not chain to an outbound that is not there");
            }
        }
        config.ToJsonString().Should().NotContain("fragment-out");

        var rules = Rules(config, core);
        var block = SiteRule(rules, core, Global.BlockTag, "domain:ads.example", "domain_suffix", "ads.example");
        var direct = SiteRule(rules, core, Global.DirectTag, "domain:bank.example", "domain_suffix", "bank.example");
        var proxy = SiteRule(rules, core, Global.ProxyTag, "domain:video.example", "domain_suffix", "video.example");
        block.Should().BeGreaterThanOrEqualTo(0);
        direct.Should().BeGreaterThan(block, "the provider's order is kept");
        proxy.Should().BeGreaterThan(direct);
        SiteRule(rules, core, Global.DirectTag, "full:shop.example.ru", "domain", "shop.example.ru").Should().BeGreaterThanOrEqualTo(0);
        IpRule(rules, core, Global.DirectTag, "203.0.113.0/24").Should().BeGreaterThanOrEqualTo(0);
        IpRule(rules, core, Global.DirectTag, "0.0.0.0/0").Should().Be(-1);
        rules.Should().Contain(rule => Target(rule, core) == Global.BlockTag && Strings(rule["protocol"]).Contains("bittorrent"));
        rules.Should().Contain(rule => Target(rule, core) == Global.BlockTag
            && Strings(rule["network"]).Contains("udp") && Strings(rule["port"]).Contains("443"));
        AssertGameRule(rules, core, tun);
    }

    /// <summary>
    /// A rule of the server's routing that names sites or addresses and a port, network or
    /// protocol: when a core cannot read any of its sites (sing-box and the provider's own geo
    /// file), the rule must go, not turn into "everything on that port". A direct rule widened
    /// that way would send every HTTPS connection past the VPN.
    /// </summary>
    [Test]
    [Arguments(ECoreType.Xray)]
    [Arguments(ECoreType.sing_box)]
    public void ServerRule_WithSitesTheCoreCannotRead_ShouldNotWidenToAPort(ECoreType core)
    {
        var profile = SvoRayServerRouting.Parse("""
            {"Geositeurl":"https://cdn.example/geosite.dat","Geoipurl":"https://cdn.example/geoip.dat",
             "Rules":[
               {"Outbound":"direct","Domain":["geosite:steam"],"Port":"443"},
               {"Outbound":"direct","Ip":["geoip:direct"],"Network":"udp"},
               {"Outbound":"block","Domain":["geosite:steam"],"Protocol":["bittorrent"]}
             ]}
            """);
        profile.Should().NotBeNull();
        profile!.Rules.Should().HaveCount(3);
        var inputs = new SvoRayRoutingInputs
        {
            ServerProfile = profile,
            GeoSiteTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "steam" },
            GeoIpTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "direct" },
        };
        var node = core == ECoreType.Xray
            ? CoreConfigTestFactory.CreateVmessNode(core)
            : CoreConfigTestFactory.CreateSocksNode(core);
        var settings = Settings(true, gameMode: false);
        settings.BypassTorrents = false; // Isolate the provider's rules from the local protocol-only rule.
        var (_, context) = Prepare(node, core, true, SvoRayRoutingHandler.BuildRules(settings, inputs));

        var rules = Rules(Generate(context, core), core);

        // Every rule with a port, network or protocol to direct or block also names what it is for.
        string[] matchers = core == ECoreType.Xray
            ? ["domain", "ip", "process", "inboundTag"]
            : ["domain", "domain_suffix", "domain_keyword", "domain_regex", "geosite", "rule_set", "ip_cidr", "geoip",
                "ip_is_private", "process_name", "process_path", "process_path_regex", "inbound"];
        var widened = rules.Where(rule => Target(rule, core) == Global.DirectTag
                                          && (rule["port"] is not null || rule["network"] is not null || rule["protocol"] is not null)
                                          && !matchers.Any(m => rule[m] is not null))
            .Select(rule => rule.ToJsonString())
            .ToList();
        widened.Should().BeEmpty();
        rules.Where(rule => Target(rule, core) == Global.BlockTag
                            && Strings(rule["protocol"]).Contains("bittorrent")
                            && !matchers.Any(m => rule[m] is not null))
            .Should().BeEmpty("a block rule for one site's torrents must not block every torrent");
        if (core == ECoreType.Xray)
        {
            // Xray reads the provider's file, so its rules arrive as written.
            rules.Should().Contain(rule => Target(rule, core) == Global.DirectTag
                && Strings(rule["domain"]).Contains("ext:svoray_geosite.dat:steam") && Strings(rule["port"]).Contains("443"));
        }
    }

    [Test]
    [MethodDataSource(nameof(CoresAndModes))]
    public void TorrentBypass_ShouldMatchProcessOrProtocolIndependently(ECoreType core, bool tun)
    {
        var settings = JsonUtils.Deserialize<SvoRayItem>("{}")!;
        settings.BypassTorrents.Should().BeTrue();
        settings.Mode = tun ? ESvoRayMode.Tun : ESvoRayMode.Proxy;
        var node = core == ECoreType.Xray
            ? CoreConfigTestFactory.CreateVmessNode(core)
            : CoreConfigTestFactory.CreateSocksNode(core);
        var process = core == ECoreType.Xray ? "process" : "process_name";

        foreach (var enabled in new[] { true, false })
        {
            settings.BypassTorrents = enabled;
            var expected = enabled && tun ? 1 : 0;
            var items = SvoRayRoutingHandler.BuildRules(settings);
            items.Count(r => r.Enabled && r.Remarks == ResUI.SvoRayRuleTorrentsDirect).Should().Be(2 * expected);
            items.Count(r => r.Process?.Count > 0).Should().Be(expected);
            items.Count(r => r.Protocol?.Contains("bittorrent") == true).Should().Be(expected);

            var (_, context) = Prepare(node, core, tun, items);
            var rules = Rules(Generate(context, core), core);
            var clients = rules.Where(r => Strings(r[process]).Contains("qbittorrent.exe")).ToList();
            var protocols = rules.Where(r => Strings(r["protocol"]).Contains("bittorrent")).ToList();
            clients.Should().HaveCount(expected);
            protocols.Should().HaveCount(expected);
            foreach (var rule in clients)
            {
                Target(rule, core).Should().Be(Global.DirectTag);
                Strings(rule["protocol"]).Should().BeEmpty();
            }
            foreach (var rule in protocols)
            {
                Target(rule, core).Should().Be(Global.DirectTag);
                Strings(rule[process]).Should().BeEmpty();
            }
        }
    }

    /// <summary>Rules from a full config sit between the user's list and the tail, with game mode first.</summary>
    [Test]
    public void GameMode_ShouldStayFirstWithRulesFromAFullConfig()
    {
        var profile = SvoRayServerRouting.Parse(SvoRayServerRouting.FromSubscription(null, null, XrayFullConfig));

        var rules = SvoRayRoutingHandler.BuildRules(Settings(tun: true), Inputs(profile));

        rules[0].Remarks.Should().Be(ResUI.SvoRayRuleGamesDirect);
        rules[0].Process.Should().Contain(GameFolder);
        rules[1].Process.Should().Equal(SvoRayTorrents.ProcessNames);
        rules[1].Protocol.Should().BeNullOrEmpty();
        rules[2].Protocol.Should().Equal("bittorrent");
        rules[2].Process.Should().BeNullOrEmpty();
        rules[3].Domain.Should().Equal("domain:mine.example");
        rules.Last().OutboundTag.Should().Be(Global.ProxyTag);
        var serverRules = rules.FindIndex(r => r.Remarks == ResUI.SvoRayRuleServerBlock);
        serverRules.Should().BeGreaterThan(3);
        rules.Count(r => r.Process?.Count > 0).Should().Be(2);
    }
}
