using ServiceLib.Common;
using ServiceLib.Services.CoreConfig;
using ServiceLib.Tests.CoreConfig;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// A subscription body, pasted text or a QR code that is a whole Xray or sing-box config gives
/// SvoRay its servers and its routing, never the rest of the config: SvoRay builds the config the
/// cores run.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRaySubscriptionJsonTests
{
    private const string SystemFile = @"C:\\Windows\\System32\\svoray-test.txt";

    private const string XrayConfig = $$"""
        {
          "remarks": "Server NL",
          "log": { "loglevel": "warning", "access": "{{SystemFile}}", "error": "{{SystemFile}}" },
          "api": { "tag": "api", "services": ["HandlerService"] },
          "stats": {},
          "inbounds": [
            { "tag": "socks", "listen": "0.0.0.0", "port": 10808, "protocol": "socks", "settings": { "auth": "noauth" } }
          ],
          "outbounds": [
            { "tag": "proxy", "protocol": "vless", "sendThrough": "0.0.0.0",
              "settings": { "vnext": [ { "address": "203.0.113.10", "port": 443,
                "users": [ { "id": "00000000-0000-0000-0000-000000000001", "encryption": "none" } ] } ] },
              "streamSettings": { "network": "tcp", "security": "tls",
                "tlsSettings": { "serverName": "example.com", "masterKeyLog": "{{SystemFile}}",
                  "certificates": [ { "certificateFile": "{{SystemFile}}", "keyFile": "{{SystemFile}}" } ] } },
              "proxySettings": { "tag": "direct" } },
            { "tag": "direct", "protocol": "freedom" },
            { "tag": "block", "protocol": "blackhole" }
          ],
          "routing": {
            "domainStrategy": "IPIfNonMatch",
            "rules": [
              { "type": "field", "inboundTag": ["api"], "outboundTag": "api" },
              { "type": "field", "domain": ["domain:ads.example"], "outboundTag": "block" },
              { "type": "field", "domain": ["domain:bank.example", "full:shop.example.ru"], "outboundTag": "direct" },
              { "type": "field", "ip": ["203.0.113.0/24"], "outboundTag": "direct" },
              { "type": "field", "ip": ["0.0.0.0/0"], "outboundTag": "direct" },
              { "type": "field", "domain": ["domain:video.example"], "outboundTag": "proxy" }
            ]
          }
        }
        """;

    private const string SingboxConfig = $$"""
        {
          "log": { "level": "info", "output": "{{SystemFile}}" },
          "experimental": {
            "clash_api": { "external_controller": "0.0.0.0:9090", "external_ui": "C:\\Windows\\svoray-ui",
              "external_ui_download_url": "https://example.invalid/ui.zip" },
            "cache_file": { "enabled": true, "path": "{{SystemFile}}" }
          },
          "inbounds": [ { "type": "mixed", "tag": "mixed-in", "listen": "0.0.0.0", "listen_port": 2080 } ],
          "outbounds": [
            { "type": "trojan", "tag": "proxy", "server": "203.0.113.20", "server_port": 443, "password": "secret",
              "tls": { "enabled": true, "server_name": "example.com", "certificate_path": "{{SystemFile}}" } },
            { "type": "direct", "tag": "direct" },
            { "type": "block", "tag": "block" }
          ],
          "route": {
            "rules": [
              { "domain_suffix": ["ads.example"], "action": "reject" },
              { "domain_suffix": ["bank.example"], "domain": ["shop.example.ru"], "outbound": "direct" },
              { "ip_cidr": ["203.0.113.0/24"], "outbound": "direct" },
              { "ip_cidr": ["0.0.0.0/0", "::/0"], "outbound": "direct" },
              { "domain_suffix": ["video.example"], "outbound": "proxy" }
            ]
          }
        }
        """;

    private static async Task<(Config Config, string SubId)> SetUpAsync()
    {
        var config = CoreConfigTestFactory.CreateConfig();
        CoreConfigTestFactory.BindAppManagerConfig(config);
        SQLiteHelper.Instance.CreateTable<SubItem>();
        SQLiteHelper.Instance.CreateTable<ProfileItem>();
        var subId = $"sub-{Guid.NewGuid():N}";
        await SQLiteHelper.Instance.ReplaceAsync(new SubItem { Id = subId, Remarks = "sub", Url = "https://example.invalid/sub" });
        return (config, subId);
    }

    [Test]
    [Arguments(XrayConfig, ECoreType.Xray)]
    [Arguments(SingboxConfig, ECoreType.sing_box)]
    public async Task Subscription_FullConfig_ShouldGiveOnlyItsServers(string body, ECoreType coreType)
    {
        var (config, subId) = await SetUpAsync();

        var count = await ConfigHandler.AddBatchServers(config, body, subId, true);
        var profiles = await AppManager.Instance.ProfileItems(subId) ?? [];

        count.Should().Be(1);
        await AssertOnlyServersAsync(config, profiles, coreType);
    }

    [Test]
    public async Task Refresh_ShouldReplaceASavedCustomConfigAndLeaveNoOldFiles()
    {
        var (config, subId) = await SetUpAsync();
        // A server saved as a whole config before this change: refreshing replaces it.
        await SQLiteHelper.Instance.ReplaceAsync(new ProfileItem
        {
            IndexId = $"legacy-{Guid.NewGuid():N}",
            ConfigType = EConfigType.Custom,
            CoreType = ECoreType.Xray,
            Address = $"legacy-{Guid.NewGuid():N}.json",
            Remarks = "legacy",
            Subid = subId,
            IsSub = true,
        });

        (await ConfigHandler.AddBatchServers(config, XrayConfig, subId, true)).Should().Be(1);
        var first = await AppManager.Instance.ProfileItems(subId) ?? [];
        first.Should().ContainSingle().Which.ConfigType.Should().Be(EConfigType.Outbound);
        // Null once the file is gone.
        SvoRayPaths.ResolveCustomOutboundFile(first[0].Address).Should().NotBeNull();

        (await ConfigHandler.AddBatchServers(config, XrayConfig, subId, true)).Should().Be(1);
        var second = await AppManager.Instance.ProfileItems(subId) ?? [];
        second.Should().ContainSingle().Which.IndexId.Should().NotBe(first[0].IndexId);
        // The replaced server's own copy goes with it.
        SvoRayPaths.ResolveCustomOutboundFile(first[0].Address).Should().BeNull();
    }

    [Test]
    [Arguments(XrayConfig, ECoreType.Xray)]
    [Arguments(SingboxConfig, ECoreType.sing_box)]
    public async Task Clipboard_FullConfig_ShouldGiveOnlyItsServers(string text, ECoreType coreType)
    {
        var (config, _) = await SetUpAsync();
        var before = (await AppManager.Instance.ProfileItems(string.Empty) ?? []).Select(p => p.IndexId).ToHashSet();

        var count = await ConfigHandler.AddBatchServers(config, text, string.Empty, false);
        var added = (await AppManager.Instance.ProfileItems(string.Empty) ?? []).Where(p => !before.Contains(p.IndexId)).ToList();

        count.Should().Be(1);
        await AssertOnlyServersAsync(config, added, coreType);
    }

    private static async Task AssertOnlyServersAsync(Config config, List<ProfileItem> profiles, ECoreType coreType)
    {
        profiles.Should().ContainSingle();
        var server = profiles[0];
        server.ConfigType.Should().Be(EConfigType.Outbound);
        server.CoreType.Should().Be(coreType);

        var file = SvoRayPaths.ResolveCustomOutboundFile(server.Address);
        file.Should().NotBeNull();
        var saved = await File.ReadAllTextAsync(file!);
        saved.Should().NotContain("svoray-test").And.NotContain("inbounds").And.NotContain("proxySettings")
            .And.NotContain("sendThrough");

        var context = CoreConfigTestFactory.CreateContext(config, server, coreType);
        var (_, validation) = await CoreConfigContextBuilder.ResolveNodeAsync(context, server, false);
        validation.Success.Should().BeTrue(string.Join("; ", validation.Errors));
        var result = coreType == ECoreType.sing_box
            ? new CoreConfigSingboxService(context).GenerateClientConfigContent()
            : new CoreConfigV2rayService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue(result.Msg);

        AssertNothingDangerous(result.Data!.ToString()!);
    }

    /// <summary>No field from the provider's config that reaches outside the tunnel.</summary>
    private static void AssertNothingDangerous(string generated)
    {
        generated.Should().NotContain("svoray-test").And.NotContain("svoray-ui").And.NotContain("external_ui")
            .And.NotContain("example.invalid").And.NotContain("masterKeyLog");
        foreach (var listen in Values(JsonNode.Parse(generated), "listen"))
        {
            IPAddress.IsLoopback(IPAddress.Parse(listen)).Should().BeTrue($"listen {listen}");
        }
    }

    private static IEnumerable<string> Values(JsonNode? node, string key)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, value) in obj)
                {
                    if (name == key && value is JsonValue v)
                    {
                        yield return v.ToString();
                    }
                    foreach (var inner in Values(value, key))
                    {
                        yield return inner;
                    }
                }
                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    foreach (var inner in Values(item, key))
                    {
                        yield return inner;
                    }
                }
                break;
        }
    }

    [Test]
    [Arguments(XrayConfig)]
    [Arguments(SingboxConfig)]
    public void Routing_FromFullConfig_ShouldDecideLikeTheSameHappProfile(string body)
    {
        var fromConfig = SvoRayServerRouting.Parse(SvoRayServerRouting.FromSubscription(null, null, body));
        var happ = SvoRayServerRouting.Parse(JsonUtils.Serialize(new SvoRayServerRoutingProfile
        {
            BlockSites = ["domain:ads.example"],
            ProxySites = ["domain:video.example"],
            DirectSites = ["domain:bank.example", "full:shop.example.ru"],
            DirectIp = ["203.0.113.0/24", "0.0.0.0/0"],
        }));

        fromConfig.Should().NotBeNull();
        happ.Should().NotBeNull();
        Decisions(fromConfig!).Should().BeEquivalentTo(Decisions(happ!));
        // The whole internet direct is not honoured from either.
        Decisions(fromConfig!).Should().NotContain(d => d.Entry == "0.0.0.0/0" || d.Entry == "::/0");
    }

    private static List<(string Tag, string Entry)> Decisions(SvoRayServerRoutingProfile profile)
    {
        var rules = SvoRayRoutingHandler.BuildRules(
            new SvoRayItem { UseServerRouting = true },
            new SvoRayRoutingInputs { ServerProfile = profile });
        return rules
            .Where(r => r.Remarks is { } remarks && (remarks == ResUI.SvoRayRuleServerBlock
                                                     || remarks == ResUI.SvoRayRuleServerDirect
                                                     || remarks == ResUI.SvoRayRuleServerViaVpn))
            .SelectMany(r => (r.Domain ?? []).Concat(r.Ip ?? []).Select(e => (r.OutboundTag!, e)))
            .ToList();
    }

    [Test]
    public void Routing_ShouldKeepOnlyMatchersItUnderstands()
    {
        const string body = """
            { "inbounds": [], "outbounds": [ { "tag": "proxy", "protocol": "vless", "settings": {} },
              { "tag": "direct", "protocol": "freedom" }, { "tag": "block", "protocol": "blackhole" } ],
              "routing": { "rules": [
                { "type": "field", "source": ["10.0.0.0/8"], "outboundTag": "direct" },
                { "type": "field", "port": "0-65535", "outboundTag": "direct" },
                { "type": "field", "network": "tcp,udp", "outboundTag": "direct" },
                { "type": "field", "domain": ["domain:a.example"], "ip": ["198.51.100.0/24"], "outboundTag": "direct" },
                { "type": "field", "network": "udp", "port": "443", "outboundTag": "block" },
                { "type": "field", "protocol": ["bittorrent"], "outboundTag": "block" }
              ] } }
            """;

        var profile = SvoRayServerRouting.Parse(SvoRayServerRouting.FromSubscription(null, null, body));

        profile.Should().NotBeNull();
        profile!.Rules.Should().HaveCount(2);
        profile.Rules.Should().OnlyContain(r => r.Outbound == Global.BlockTag);
        profile.Rules[0].Port.Should().Be("443");
        profile.Rules[0].Network.Should().Be("udp");
        profile.Rules[1].Protocol.Should().Equal("bittorrent");
    }

    [Test]
    public void Routing_HeaderShouldWinAndSwitchOffShouldWinOverTheBody()
    {
        SvoRayServerRouting.FromSubscription(null, "false", XrayConfig).Should().BeNull();
        SvoRayServerRouting.FromSubscription(null, null, "vless://not-json").Should().BeNull();
    }

    [Test]
    public void HappProfile_ShouldDropOnlyEntriesThatTakeTheWholeInternetOut()
    {
        var profile = SvoRayServerRouting.Parse(JsonUtils.Serialize(new SvoRayServerRoutingProfile
        {
            DirectIp = ["0.0.0.0/0", "::/0", "0.0.0.0/1", "10.0.0.0/7", "::ffff:0:0/96", "2000::/3", "geoip:!ru",
                "geoip:ru", "10.0.0.0/8", "2001:db8::/32", "198.51.100.7"],
            DirectSites = ["domain:ru", ".com", "regexp:.", "regexp:.*", "regexp:[.]ru$", "keyword:com", "ru",
                "#comment", "geosite:category-ru", "domain:bank.example", "full:shop.example.ru", "yandex"],
            ProxyIp = ["0.0.0.0/0"],
        }));

        profile.Should().NotBeNull();
        profile!.DirectIp.Should().Equal("geoip:ru", "10.0.0.0/8", "2001:db8::/32", "198.51.100.7");
        profile.DirectSites.Should().Equal("domain:ru", ".com", "regexp:[.]ru$", "keyword:com", "ru", "geosite:category-ru",
            "domain:bank.example", "full:shop.example.ru", "yandex");
        // Sending everything through the VPN is not a leak.
        profile.ProxyIp.Should().Equal("0.0.0.0/0");
        profile.Dropped.Should().Contain("direct 0.0.0.0/0").And.Contain("direct regexp:.").And.NotContain("direct domain:ru");
    }

    [Test]
    public async Task LegacyCustomConfig_ShouldRunWithoutFilesApisOrOpenListeners()
    {
        var config = CoreConfigTestFactory.CreateConfig();
        CoreConfigTestFactory.BindAppManagerConfig(config);
        foreach (var (body, coreType) in new[] { (XrayConfig, ECoreType.Xray), (SingboxConfig, ECoreType.sing_box) })
        {
            // A folder of the test's own with fixed names; a custom server's address may be a full local path.
            var folder = Directory.CreateTempSubdirectory("svoray-legacy-");
            var source = Path.Combine(folder.FullName, "legacy.json");
            var target = Path.Combine(folder.FullName, "generated.json");
            await File.WriteAllTextAsync(source, body);
            try
            {
                var node = new ProfileItem { IndexId = "legacy", ConfigType = EConfigType.Custom, CoreType = coreType, Address = source, Remarks = "legacy" };
                var context = CoreConfigTestFactory.CreateContext(config, node, coreType);

                var result = await CoreConfigHandler.GenerateClientConfig(context, target);

                result.Success.Should().BeTrue(result.Msg);
                var generated = await File.ReadAllTextAsync(target);
                AssertNothingDangerous(generated);
                var root = (JsonObject)JsonNode.Parse(generated)!;
                root.Select(p => p.Key).Should().NotContain(["api", "stats", "experimental", "services"]);
                generated.Should().NotContain("certificate_path").And.NotContain("certificateFile");
                Values(JsonNode.Parse(generated), "listen").Should().NotBeEmpty();
            }
            finally
            {
                folder.Delete(recursive: true);
            }
        }
    }

    [Test]
    public async Task CustomOutbound_ShouldKeepOnlyServerFieldsWhenTheConfigIsBuilt()
    {
        var config = CoreConfigTestFactory.CreateConfig();
        CoreConfigTestFactory.BindAppManagerConfig(config);
        // A folder of the test's own with fixed names; a custom outbound's address may be a full local path.
        var folder = Directory.CreateTempSubdirectory("svoray-outbound-");
        var file = Path.Combine(folder.FullName, "outbound.json");
        await File.WriteAllTextAsync(file, $$"""
            { "protocol": "trojan", "tag": "{{"{{tag}}"}}", "sendThrough": "0.0.0.0",
              "settings": { "servers": [ { "address": "203.0.113.30", "port": 443, "password": "x" } ] },
              "streamSettings": { "security": "tls", "tlsSettings": { "masterKeyLog": "{{SystemFile}}" } } }
            """);
        var freedom = Path.Combine(folder.FullName, "freedom.json");
        await File.WriteAllTextAsync(freedom, """{ "protocol": "freedom", "settings": {} }""");
        try
        {
            var node = CoreConfigTestFactory.CreateCustomOutboundNode(ECoreType.Xray, "custom-ob", "custom", file);
            var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.Xray);
            var (_, validation) = await CoreConfigContextBuilder.ResolveNodeAsync(context, node, false);
            validation.Success.Should().BeTrue();
            var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();
            result.Success.Should().BeTrue(result.Msg);
            AssertNothingDangerous(result.Data!.ToString()!);
            result.Data!.ToString().Should().Contain("203.0.113.30").And.NotContain("sendThrough\": \"0.0.0.0");

            var local = CoreConfigTestFactory.CreateCustomOutboundNode(ECoreType.Xray, "custom-free", "free", freedom);
            var (_, refused) = await CoreConfigContextBuilder.ResolveNodeAsync(
                CoreConfigTestFactory.CreateContext(config, local, ECoreType.Xray), local, false);
            refused.Success.Should().BeFalse();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test]
    public async Task OversizedBody_ShouldBeRefusedWithoutReadingItAll()
    {
        // 64 MB of zeros, gzip-compressed to a few dozen kilobytes.
        using var packed = new MemoryStream();
        await using (var gzip = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < 64; i++)
            {
                await gzip.WriteAsync(zeros);
            }
        }
        var body = packed.ToArray();

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var server = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(stop.Token);
                var stream = client.GetStream();
                var request = new byte[8192];
                _ = await stream.ReadAsync(request, stop.Token);
                var head = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Encoding: gzip\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                try
                {
                    await stream.WriteAsync(head, stop.Token);
                    await stream.WriteAsync(body, stop.Token);
                }
                catch (IOException)
                {
                    // The client gave up on the body, as it should.
                }
            }
        });

        try
        {
            var result = await new DownloadService().TryDownloadStringWithHeaders($"http://127.0.0.1:{port}/sub", (IWebProxy?)null, "test");
            (result?.Content.Length ?? 0).Should().BeLessThanOrEqualTo((int)DownloadStringResult.MaxContentBytes);
        }
        finally
        {
            stop.Cancel();
            listener.Stop();
            try
            {
                await server;
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
            }
        }
    }

    [Test]
    public async Task ReadCapped_ShouldStopAtTheLimit()
    {
        var act = () => DownloadStringResult.ReadCappedAsync(new MemoryStream(new byte[2048]), 1024);
        await act.Should().ThrowAsync<InvalidDataException>();
        (await DownloadStringResult.ReadCappedAsync(new MemoryStream(new byte[1024]), 1024)).Should().HaveCount(1024);
    }
}
