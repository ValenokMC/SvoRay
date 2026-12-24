using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Handler.Fmt;
using ServiceLib.Models;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The configs SvoRay generates for every protocol it ships, with TUN off and on. Each one must
/// generate here; with SVORAY_CORE_FIXTURES=1 they are also written to core-fixtures next to the
/// test assembly (Verify-Build.ps1 picks them up from there) so the
/// core update bot can run them through a new xray.exe / sing-box.exe ("xray run -test",
/// "sing-box check") before a release is made with it. See .github/workflows/core-update.yml.
/// All addresses and keys are made up.
/// Runs on its own: it binds TUN and non-TUN configs to the shared AppManager, which would
/// change what the other core config tests generate if they ran at the same time.
/// </summary>
[NotInParallel]
public class CoreFixtureConfigTests
{
    public const string FixturesVariable = "SVORAY_CORE_FIXTURES";

    /// <summary>Folder next to the test assembly the configs go to when the variable is "1".</summary>
    public const string FixturesFolder = "core-fixtures";

    private const string Uuid = "11111111-2222-3333-4444-555555555555";
    private const string RealityKey = "iAhl0UhVWHvBUuVGyTPbsvaSuzN9cgqFKSyP8hfuZ2k";

    // name, share link, generated for Xray, generated for sing-box
    public static IEnumerable<(string Name, string Link, bool Xray, bool Singbox)> Links() =>
    [
        ("vless-reality-xhttp", $"vless://{Uuid}@example.com:443?encryption=none&security=reality&sni=www.example.com&fp=chrome&pbk={RealityKey}&sid=ab&type=xhttp&path=%2F&mode=auto&extra=%7B%22xPaddingBytes%22%3A%22100-1000%22%7D#x", true, false),
        ("vless-reality-vision", $"vless://{Uuid}@example.com:443?encryption=none&flow=xtls-rprx-vision&security=reality&sni=www.example.com&fp=firefox&pbk={RealityKey}&sid=ab&type=tcp#x", true, true),
        // No fp in the link: the default fingerprint fills in (xray) and Reality still gets uTLS (sing-box).
        ("vless-reality-nofp", $"vless://{Uuid}@example.com:443?encryption=none&flow=xtls-rprx-vision&security=reality&sni=www.example.com&pbk={RealityKey}&sid=ab&type=tcp#x", true, true),
        ("vless-tls-ws", $"vless://{Uuid}@example.com:443?encryption=none&security=tls&sni=example.com&fp=chrome&alpn=http%2F1.1&type=ws&host=example.com&path=%2Fws#x", true, true),
        ("vless-tls-grpc", $"vless://{Uuid}@example.com:443?encryption=none&security=tls&sni=example.com&type=grpc&serviceName=svc&mode=gun#x", true, true),
        ("trojan-tls", "trojan://secret@example.com:443?security=tls&sni=example.com&type=tcp#x", true, true),
        ("shadowsocks", "ss://MjAyMi1ibGFrZTMtYWVzLTEyOC1nY206WXpJd09HTXhNamd4WldReU5XRTFOZz09@example.com:8388#x", true, true),
        ("hysteria2-salamander", "hysteria2://secret@example.com:443?sni=example.com&obfs=salamander&obfs-password=pass#x", true, true),
        ("hysteria2-hop", "hysteria2://secret@example.com:443?sni=example.com&mport=20000-30000#x", true, true),
        ("tuic", $"tuic://{Uuid}:secret@example.com:443?sni=example.com&congestion_control=bbr&alpn=h3#x", false, true),
        // WireGuard with the DNS of its config, as WARP imports carry it (upstream emits it as remoteDNS).
        ("wireguard", "wireguard://AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA%3D@example.com:51820?publickey=ISIjJCUmJygpKissLS4vMDEyMzQ1Njc4OTo7PD0%2BP0A%3D&address=172.16.0.2%2F32%2C%20fd00%3A%3A2%2F128&mtu=1280&dns=1.1.1.1%2C%202606%3A4700%3A4700%3A%3A1111#x", true, true),
    ];

    [Test]
    [MethodDataSource(nameof(Links))]
    public void GeneratedConfigs_ShouldBuildForEveryShippedProtocol(string name, string link, bool xray, bool singbox)
    {
        var node = FmtHandler.ResolveConfig(link, out var msg);
        node.Should().NotBeNull(msg);
        node!.IndexId = name;
        // Import does this for the QUIC protocols (ConfigHandler.AddHysteria2Server/AddTuicServer):
        // they always run over TLS, and their links do not say so.
        if (node.ConfigType is EConfigType.Hysteria2 or EConfigType.TUIC && node.StreamSecurity.IsNullOrEmpty())
        {
            node.StreamSecurity = Global.StreamSecurity;
        }

        foreach (var tun in new[] { false, true })
        {
            if (xray)
            {
                Write($"xray-{name}{(tun ? "-tun" : "")}.json", Generate(node, ECoreType.Xray, tun));
            }
            if (singbox)
            {
                Write($"singbox-{name}{(tun ? "-tun" : "")}.json", Generate(node, ECoreType.sing_box, tun));
            }
        }
    }

    /// <summary>Server port and local SOCKS port the smoke configs carry; Test-CoreSmoke.ps1 swaps them for free ones.</summary>
    public const int SmokeServerPort = 41001;

    public const int SmokeLocalPort = 41808;

    public const string SmokeMethod = "aes-128-gcm";

    /// <summary>
    /// The client configs Test-CoreSmoke.ps1 starts for real: a Shadowsocks server on loopback,
    /// proxy mode (no TUN), for both cores. The script swaps the two marker ports above for
    /// free ones and runs a matching server core.
    /// </summary>
    [Test]
    public void GeneratedConfigs_ShouldBuildForCoreSmokeTest()
    {
        // A fresh value each run: the script reads it back from the generated client config.
        var userInfo = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{SmokeMethod}:{Guid.NewGuid():N}"));
        foreach (var core in new[] { ECoreType.Xray, ECoreType.sing_box })
        {
            var node = FmtHandler.ResolveConfig($"ss://{userInfo}@127.0.0.1:{SmokeServerPort}#smoke", out var msg);
            node.Should().NotBeNull(msg);
            node!.IndexId = "smoke";
            var content = Generate(node, core, false, localPort: SmokeLocalPort);
            content.Should().Contain(SmokeServerPort.ToString()).And.Contain(SmokeLocalPort.ToString());
            Write($"{(core == ECoreType.Xray ? "xray" : "singbox")}-smoke.json", content);
        }
    }

    /// <summary>Standby server port and probe target port of the failover smoke configs; Test-CoreSmoke.ps1 swaps them too.</summary>
    public const int SmokeStandbyPort = 41002;

    public const int SmokeProbePort = 41003;

    /// <summary>
    /// The core's own failover for an "Auto (fastest)" subscription (SvoRayAutoFailover): the
    /// Xray balancer and the sing-box group, with and without TUN.
    /// </summary>
    [Test]
    public void GeneratedConfigs_ShouldBuildWithAutoFailover()
    {
        var servers = new[] { "vless-tls-ws", "trojan-tls", "shadowsocks", "vless-reality-vision" }
            .Select(name =>
            {
                var node = FmtHandler.ResolveConfig(Links().Single(l => l.Name == name).Link, out _)!;
                node.IndexId = $"failover-{name}";
                node.Subid = "failover";
                node.Address = $"{name}.example.com";
                return node;
            })
            .ToList();
        foreach (var tun in new[] { false, true })
        {
            var xray = Generate(servers[1], ECoreType.Xray, tun, failoverCandidates: servers);
            var singbox = Generate(servers[1], ECoreType.sing_box, tun, failoverCandidates: servers);
            xray.Should().Contain(SvoRayAutoFailover.XrayBalancerTag).And.Contain(SvoRayAutoFailover.StandbyTag(2));
            singbox.Should().Contain("urltest").And.Contain(SvoRayAutoFailover.SingboxSelectorTag);
            Write($"xray-auto-failover{(tun ? "-tun" : "")}.json", xray);
            Write($"singbox-auto-failover{(tun ? "-tun" : "")}.json", singbox);
        }
    }

    /// <summary>
    /// The client configs of Test-CoreSmoke.ps1's failover test: two Shadowsocks servers on
    /// loopback in one "Auto" subscription, the first one chosen, both cores probing a local
    /// target. The script stops the chosen server and expects the request to come back through
    /// the other one without a restart.
    /// </summary>
    [Test]
    public void GeneratedConfigs_ShouldBuildForFailoverSmokeTest()
    {
        var userInfo = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{SmokeMethod}:{Guid.NewGuid():N}"));
        foreach (var core in new[] { ECoreType.Xray, ECoreType.sing_box })
        {
            var servers = new[] { ("smoke-a", SmokeServerPort), ("smoke-b", SmokeStandbyPort) }
                .Select(s =>
                {
                    var node = FmtHandler.ResolveConfig($"ss://{userInfo}@127.0.0.1:{s.Item2}#{s.Item1}", out _)!;
                    node.IndexId = s.Item1;
                    node.Subid = "smoke";
                    return node;
                })
                .ToList();
            var content = Generate(servers[0], core, false, localPort: SmokeLocalPort, failoverCandidates: servers,
                probeUrl: $"http://127.0.0.1:{SmokeProbePort}/");
            content.Should().Contain(SmokeStandbyPort.ToString()).And.Contain(SmokeProbePort.ToString());
            Write($"{(core == ECoreType.Xray ? "xray" : "singbox")}-failover-smoke.json", content);
        }
    }

    /// <summary>
    /// LAN access on (SvoRayLanAccess): the password port and the rule that keeps it off this
    /// computer, for both cores, with and without TUN.
    /// </summary>
    [Test]
    public void GeneratedConfigs_ShouldBuildWithLanAccess()
    {
        var link = Links().Single(l => l.Name == "vless-tls-ws").Link;
        foreach (var core in new[] { ECoreType.Xray, ECoreType.sing_box })
        {
            foreach (var tun in new[] { false, true })
            {
                var node = FmtHandler.ResolveConfig(link, out var msg);
                node.Should().NotBeNull(msg);
                node!.IndexId = "lan";
                var prefix = core == ECoreType.Xray ? "xray" : "singbox";
                Write($"{prefix}-lan-access{(tun ? "-tun" : "")}.json", Generate(node, core, tun, lan: true));
            }
        }
    }

    /// <summary>
    /// The DNS a connect writes: the server's addresses as hosts, local names to the router, and
    /// the direct DNS list with DNS over HTTPS by address and the network's servers.
    /// </summary>
    [Test]
    public async Task GeneratedConfigs_ShouldBuildWithServerHostsAndLocalNames()
    {
        try
        {
            await SvoRayServerAddresses.ResolveAsync(
                "example.com",
                _ => Task.FromResult(new[] { System.Net.IPAddress.Parse("203.0.113.10") }),
                preferKnown: false);
            var router = System.Net.IPAddress.Parse("192.168.1.1");
            SvoRayLocalNames.Set(router, [router]);

            var node = FmtHandler.ResolveConfig(Links().Single(l => l.Name == "vless-tls-ws").Link, out _)!;
            node.IndexId = "dns-fallbacks";
            foreach (var tun in new[] { false, true })
            {
                Write($"xray-dns-fallbacks{(tun ? "-tun" : "")}.json", Generate(node, ECoreType.Xray, tun, directDns: true));
                Write($"singbox-dns-fallbacks{(tun ? "-tun" : "")}.json", Generate(node, ECoreType.sing_box, tun, directDns: true));
            }
            // LAN access on top: the LAN block rule and the API secret beside the DNS hosts.
            foreach (var core in new[] { ECoreType.Xray, ECoreType.sing_box })
            {
                var content = Generate(node, core, true, directDns: true, lan: true);
                content.Should().Contain("203.0.113.10").And.Contain("\"socks3\"").And.Contain("127.0.0.0/8");
                if (core == ECoreType.sing_box)
                {
                    content.Should().Contain(SvoRayCoreApi.Secret);
                }
                Write($"{(core == ECoreType.Xray ? "xray" : "singbox")}-dns-fallbacks-lan-tun.json", content);
            }
        }
        finally
        {
            SvoRayServerAddresses.Reset();
            SvoRayLocalNames.Set(null, []);
        }
    }

    [Test]
    [Arguments("vless", "vnext", "", "\"id\":\"" + Uuid + "\",\"encryption\":\"none\"")]
    [Arguments("vmess", "vnext", "", "\"id\":\"" + Uuid + "\",\"security\":\"auto\",\"alterId\":0")]
    [Arguments("trojan", "servers", "\"password\":\"example\"", "")]
    [Arguments("shadowsocks", "servers", """
        "method":"aes-128-gcm","password":"example","uot":true,"uotVersion":2,"ivCheck":true
        """, "")]
    [Arguments("socks", "servers", "", "\"user\":\"example\",\"pass\":\"example\"")]
    [Arguments("http", "servers", "\"headers\":{\"X-Test\":\"example\"}", "\"user\":\"example\",\"pass\":\"example\"")]
    public void LegacyOutbound_ShouldGenerateFlatSettings(string protocol, string key, string serverFields, string userFields)
    {
        var expected = JsonNode.Parse("""{"address":"example.com","port":443}""")!.AsObject();
        var server = expected.DeepClone().AsObject();
        foreach (var (name, value) in JsonNode.Parse("{" + serverFields + "}")!.AsObject())
        {
            server[name] = value?.DeepClone();
            expected[name] = value?.DeepClone();
        }
        if (userFields.Length > 0)
        {
            var user = JsonNode.Parse("{" + userFields + "}")!.AsObject();
            server["users"] = new JsonArray(user);
            foreach (var (name, value) in user)
            {
                expected[name] = value?.DeepClone();
            }
        }
        var outbound = new JsonObject
        {
            ["protocol"] = protocol,
            ["settings"] = new JsonObject { [key] = new JsonArray(server) },
        };
        if (protocol is "vless" or "trojan")
        {
            outbound["streamSettings"] = new JsonObject { ["security"] = "tls" };
        }
        var result = SvoRayCoreJson.SanitizeOutbound(outbound, ECoreType.Xray)!;
        JsonNode.DeepEquals(result["settings"], expected).Should().BeTrue();
        outbound["settings"]!.AsObject().ContainsKey(key).Should().BeTrue();
        Write($"xray-legacy-{protocol}.json", new JsonObject { ["outbounds"] = new JsonArray(result) }.ToJsonString());
    }

    /// <summary>
    /// A subscription that sends a whole config gives SvoRay its server only (SvoRayCoreJson);
    /// a custom config saved before that runs with its files, APIs and open listeners removed.
    /// Both must still be configs the cores accept.
    /// </summary>
    [Test]
    public void GeneratedConfigs_ShouldBuildFromSubscriptionJson()
    {
        const string xrayOutbound = $$"""
            { "tag": "proxy", "protocol": "vless", "sendThrough": "0.0.0.0", "proxySettings": { "tag": "fragment" },
              "settings": { "vnext": [ { "address": "example.com", "port": 443,
                "users": [ { "id": "{{Uuid}}", "encryption": "none", "flow": "xtls-rprx-vision" } ] } ] },
              "streamSettings": { "network": "tcp", "security": "reality",
                "realitySettings": { "serverName": "www.example.com", "fingerprint": "chrome", "publicKey": "{{RealityKey}}", "shortId": "ab" },
                "sockopt": { "dialerProxy": "fragment" } } }
            """;
        const string singboxOutbound = """
            { "type": "trojan", "tag": "proxy", "server": "example.com", "server_port": 443, "password": "secret",
              "tls": { "enabled": true, "server_name": "example.com", "certificate_path": "C:/Windows/cert.pem",
                "utls": { "enabled": true, "fingerprint": "chrome" } } }
            """;
        foreach (var (core, outbound) in new[] { (ECoreType.Xray, xrayOutbound), (ECoreType.sing_box, singboxOutbound) })
        {
            var node = CoreConfigTestFactory.CreateCustomOutboundNode(core, $"json-{core}", "json");
            foreach (var tun in new[] { false, true })
            {
                var content = SvoRayCoreJson.SanitizeOutboundText(outbound, core);
                content.Should().NotBeNull();
                var prefix = core == ECoreType.Xray ? "xray" : "singbox";
                Write($"{prefix}-json-subscription{(tun ? "-tun" : "")}.json", Generate(node, core, tun, content));
            }
        }

        const string xrayLegacy = $$"""
            { "remarks": "legacy", "log": { "loglevel": "warning", "access": "C:/Windows/a.txt", "error": "C:/Windows/e.txt" },
              "api": { "tag": "api", "services": ["StatsService"] }, "stats": {},
              "policy": { "system": { "statsOutboundUplink": true } },
              "inbounds": [
                { "tag": "socks", "listen": "0.0.0.0", "port": 10808, "protocol": "socks", "settings": { "auth": "noauth", "udp": true } },
                { "tag": "api", "port": 10085, "protocol": "dokodemo-door", "settings": { "address": "127.0.0.1" } } ],
              "outbounds": [
                { "tag": "proxy", "protocol": "vless", "settings": { "vnext": [ { "address": "example.com", "port": 443,
                  "users": [ { "id": "{{Uuid}}", "encryption": "none" } ] } ] },
                  "streamSettings": { "network": "tcp", "security": "tls", "tlsSettings": { "serverName": "example.com", "masterKeyLog": "C:/Windows/k.txt" } } },
                { "tag": "direct", "protocol": "freedom" }, { "tag": "block", "protocol": "blackhole" } ],
              "routing": { "rules": [
                { "type": "field", "inboundTag": ["api"], "outboundTag": "api" },
                { "type": "field", "ip": ["geoip:private"], "outboundTag": "direct" } ] } }
            """;
        const string singboxLegacy = """
            { "log": { "level": "info", "output": "C:/Windows/box.log" },
              "experimental": { "clash_api": { "external_controller": "0.0.0.0:9090", "external_ui": "C:/Windows/ui",
                "external_ui_download_url": "https://example.com/ui.zip" }, "cache_file": { "enabled": true, "path": "C:/Windows/c.db" } },
              "inbounds": [ { "type": "mixed", "tag": "mixed-in", "listen": "0.0.0.0", "listen_port": 2080 } ],
              "outbounds": [
                { "type": "trojan", "tag": "proxy", "server": "example.com", "server_port": 443, "password": "secret",
                  "tls": { "enabled": true, "server_name": "example.com" } },
                { "type": "direct", "tag": "direct" } ],
              "route": { "rules": [ { "ip_is_private": true, "outbound": "direct" } ], "final": "proxy" } }
            """;
        Write("xray-legacy-custom.json", Sanitized(xrayLegacy, ECoreType.Xray));
        Write("singbox-legacy-custom.json", Sanitized(singboxLegacy, ECoreType.sing_box));

        static string Sanitized(string text, ECoreType core)
        {
            var content = SvoRayCoreJson.SanitizeFullConfigText(text, core);
            content.Should().NotBeNull();
            content.Should().NotContain("Windows").And.NotContain("0.0.0.0");
            return content!;
        }
    }

    /// <summary>
    /// The simple screen's whole rule set as a connect builds it: game mode, the user's list, a
    /// subscription's Happ lists and the rules of a full config it sent (ports, networks,
    /// protocols), and the tail. Both cores must accept every matcher it produces, in both modes.
    /// </summary>
    [Test]
    public void GeneratedConfigs_ShouldBuildWithServerRoutingAndGameMode()
    {
        var profile = SvoRayServerRouting.Parse("""
            {"RouteOrder":"block-proxy-direct",
             "BlockSites":["domain:ads.example"],"ProxySites":["domain:video.example","keyword:stream"],
             "ProxyIp":["198.51.100.0/24"],"DirectSites":["domain:bank.example","full:shop.example.ru","regexp:\\.ru$"],
             "DirectIp":["203.0.113.0/24","geoip:private"],
             "Rules":[
               {"Outbound":"block","Protocol":["bittorrent"]},
               {"Outbound":"block","Network":"udp","Port":"443"},
               {"Outbound":"direct","Domain":["domain:pay.example"],"Port":"443,8443"},
               {"Outbound":"direct","Ip":["192.0.2.0/24"],"Network":"tcp,udp"},
               {"Outbound":"proxy","Domain":["domain:chat.example"],"Port":"1000-2000"}
             ]}
            """);
        profile.Should().NotBeNull();
        profile!.Rules.Should().HaveCount(5);
        var inputs = new SvoRayRoutingInputs
        {
            ServerProfile = profile,
            GeoSiteTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            GeoIpTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "private" },
            GameFolders = ["C:/Games/Library/"],
        };
        var node = FmtHandler.ResolveConfig(Links().Single(l => l.Name == "vless-tls-ws").Link, out _)!;
        node.IndexId = "server-routing";
        foreach (var tun in new[] { false, true })
        {
            var settings = new SvoRayItem
            {
                Mode = tun ? ESvoRayMode.Tun : ESvoRayMode.Proxy,
                GameMode = true,
                RuleDomains = ["mine.example"],
            };
            var rules = JsonUtils.Serialize(SvoRayRoutingHandler.BuildRules(settings, inputs), false);
            var xray = Generate(node, ECoreType.Xray, tun, ruleSet: rules);
            var singbox = Generate(node, ECoreType.sing_box, tun, ruleSet: rules);
            // A Happ regexp with a backslash reaches both cores, escaped by the JSON serializer.
            xray.Should().Contain("regexp:\\\\.ru$");
            singbox.Should().Contain("\\\\.ru$");
            Write($"xray-server-routing{(tun ? "-tun" : "")}.json", xray);
            Write($"singbox-server-routing{(tun ? "-tun" : "")}.json", singbox);

            // The same with the user's list switched off: the server's rules and the tail only.
            settings.RoutingMode = ESvoRayRoutingMode.ListOff;
            var offRules = JsonUtils.Serialize(SvoRayRoutingHandler.BuildRules(settings, inputs), false);
            var xrayOff = Generate(node, ECoreType.Xray, tun, ruleSet: offRules);
            var singboxOff = Generate(node, ECoreType.sing_box, tun, ruleSet: offRules);
            xrayOff.Should().NotContain("mine.example").And.Contain("domain:video.example");
            singboxOff.Should().NotContain("mine.example").And.Contain("video.example");
            Write($"xray-server-routing-list-off{(tun ? "-tun" : "")}.json", xrayOff);
            Write($"singbox-server-routing-list-off{(tun ? "-tun" : "")}.json", singboxOff);
        }
    }

    /// <summary>
    /// TUN on a network that carries less than 1500 bytes (PPPoE): the smaller TUN MTU
    /// SvoRayTunMtu sets, with a UDP-based protocol for each core.
    /// </summary>
    [Test]
    public void GeneratedConfigs_ShouldBuildWithSmallerTunMtu()
    {
        var mtu = SvoRayTunMtu.For(1492);
        mtu.Should().BeLessThan(SvoRayTunMtu.Default);
        foreach (var (name, xray, singbox) in new[] { ("hysteria2-salamander", true, true), ("tuic", false, true) })
        {
            var node = FmtHandler.ResolveConfig(Links().Single(l => l.Name == name).Link, out var msg);
            node.Should().NotBeNull(msg);
            node!.IndexId = $"{name}-mtu";
            node.StreamSecurity = Global.StreamSecurity;
            if (xray)
            {
                var content = Generate(node, ECoreType.Xray, true, mtu: mtu);
                Regex.IsMatch(content, $"\"MTU\"\\s*:\\s*{mtu}\\b").Should().BeTrue();
                Write($"xray-{name}-tun-mtu.json", content);
            }
            if (singbox)
            {
                var content = Generate(node, ECoreType.sing_box, true, mtu: mtu);
                Regex.IsMatch(content, $"\"mtu\"\\s*:\\s*{mtu}\\b").Should().BeTrue();
                Write($"singbox-{name}-tun-mtu.json", content);
            }
        }
    }

    private static string Generate(ProfileItem node, ECoreType core, bool tun, string? customOutbound = null, bool directDns = false, bool lan = false,
        int? localPort = null, string? ruleSet = null, int mtu = SvoRayTunMtu.Default,
        List<ProfileItem>? failoverCandidates = null, string? probeUrl = null)
    {
        var config = CoreConfigTestFactory.CreateConfig(core);
        if (probeUrl is not null)
        {
            config.SpeedTestItem.SpeedPingTestUrl = probeUrl;
        }
        if (localPort is { } port)
        {
            config.Inbound[0].LocalPort = port;
        }
        if (directDns)
        {
            config.SimpleDNSItem.DirectDNS = SvoRayLocalNames.DirectDnsList();
        }
        // What a config starts with now (ConfigHandler.MigrateSvoRayItem fills an empty one).
        config.CoreBasicItem.DefFingerprint = Global.DefaultFingerprint;
        config.HysteriaItem = new HysteriaItem { UpMbps = 0, DownMbps = 0, HopInterval = 30 };
        config.TunModeItem.EnableTun = tun;
        config.TunModeItem.Mtu = mtu;
        config.TunModeItem.Stack = "gvisor";
        if (lan)
        {
            config.Inbound[0].AllowLANConn = true;
            config.Inbound[0].NewPort4LAN = true;
            config.Inbound[0].User = "user";
            config.Inbound[0].Pass = "pass";
        }
        CoreConfigTestFactory.BindAppManagerConfig(config);
        node.CoreType = core;
        var context = CoreConfigTestFactory.CreateContext(config, node, core) with
        {
            HostAddresses = lan ? ["192.0.2.10", "fe80::1"] : [],
        };
        if (directDns)
        {
            context.ProtectDomainList.Add(node.Address);
        }
        if (customOutbound is not null)
        {
            context.CustomOutboundContent[node.IndexId] = customOutbound;
        }
        if (ruleSet is not null)
        {
            context.RoutingItem.RuleSet = ruleSet;
        }
        if (failoverCandidates is not null)
        {
            foreach (var candidate in failoverCandidates)
            {
                candidate.CoreType = core;
                CoreConfigContextBuilder.ResolveNodeAsync(context, candidate, false).GetAwaiter().GetResult();
            }
            context = ServerSwitchCandidates.WithCandidates(context, failoverCandidates, autoFailover: true);
            SvoRayAutoFailover.Applies(context).Should().BeTrue();
        }

        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue(result.Msg);
        var content = result.Data?.ToString();
        content.Should().NotBeNullOrWhiteSpace();
        JsonUtils.ParseJson(content!).Should().NotBeNull();
        return content!;
    }

    private static void Write(string fileName, string content)
    {
        // The variable only switches writing on; the folder is fixed next to the test assembly,
        // so no outside value decides where files are written.
        if (Environment.GetEnvironmentVariable(FixturesVariable) != "1")
        {
            return;
        }
        var folder = Path.Combine(AppContext.BaseDirectory, FixturesFolder);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, fileName), content);
    }
}
