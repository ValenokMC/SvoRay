namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// Direct lists of the Happ routing profile work as in Happ itself (top-level zones included);
/// only a matcher that takes the whole internet out of the tunnel is dropped. Rules from a full
/// JSON config keep the strict limits. Local special-purpose ranges pass on both paths.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayHappDirectZonesTests
{
    private static string Header(string json) =>
        "happ://routing/onadd/" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

    private static SvoRayServerRoutingProfile HappProfile(string directSites, string directIp)
    {
        var json = $$"""{"Name":"P","DirectSites":[{{directSites}}],"DirectIp":[{{directIp}}]}""";
        var profile = SvoRayServerRouting.ParseHeader(Header(json));
        profile.Should().NotBeNull();
        return profile!;
    }

    [Test]
    public void Happ_ShouldKeepWholeZonesAndGeoLists()
    {
        var profile = HappProfile(
            "\"domain:ru\",\"domain:su\",\"domain:xn--p1ai\",\".ru\",\"geosite:category-ru\",\"keyword:ru\",\"regexp:[.]ru$\"",
            "\"geoip:ru\",\"geoip:private\"");

        profile.DirectSites.Should().Equal("domain:ru", "domain:su", "domain:xn--p1ai", ".ru",
            "geosite:category-ru", "keyword:ru", "regexp:[.]ru$");
        profile.DirectIp.Should().Equal("geoip:ru", "geoip:private");
        profile.Dropped.Should().BeEmpty();
    }

    [Test]
    public void Happ_ShouldDropOnlyWhatTakesTheWholeInternetOut()
    {
        var profile = HappProfile(
            "\"regexp:.\",\"regexp:.*\",\"keyword:.\",\"domain:\",\"domain:.\",\"geosite:\",\"domain:ru\",\"domain:bank.example\"",
            "\"0.0.0.0/0\",\"::/0\",\"::ffff:0:0/96\",\"0.0.0.0/1\",\"10.0.0.0/7\",\"2000::/3\",\"geoip:\",\"geoip:!ru\",\"bad/prefix\"," +
            "\"10.0.0.0/8\",\"2001:db8::/32\",\"198.51.100.7\"");

        profile.DirectSites.Should().Equal("domain:ru", "domain:bank.example");
        profile.DirectIp.Should().Equal("10.0.0.0/8", "2001:db8::/32", "198.51.100.7");
        profile.Dropped.Should().Contain("direct 0.0.0.0/0").And.Contain("direct ::/0").And.Contain("direct regexp:.")
            .And.Contain("direct keyword:.").And.HaveCount(15);
    }

    [Test]
    [Arguments("224.0.0.0/4")]
    [Arguments("240.0.0.0/4")]
    [Arguments("255.255.255.255/32")]
    [Arguments("169.254.0.0/16")]
    [Arguments("169.254.10.0/24")]
    [Arguments("239.255.255.250/32")]
    [Arguments("fe80::/10")]
    [Arguments("fc00::/7")]
    [Arguments("fd00::/8")]
    [Arguments("ff00::/8")]
    [Arguments("ff02::/16")]
    public void LocalSpecialPurposeRanges_AreNeverTooWide(string cidr)
    {
        SvoRayRuleWidth.IsTooWideIp(cidr).Should().BeFalse();
        SvoRayRuleWidth.IsTooWideIp(cidr, SvoRayRuleWidth.RuleSource.HappProfile).Should().BeFalse();
        HappProfile(string.Empty, $"\"{cidr}\"").DirectIp.Should().Equal(cidr);
    }

    [Test]
    [Arguments("192.0.0.0/3")]
    [Arguments("128.0.0.0/1")]
    [Arguments("160.0.0.0/4")]
    [Arguments("fe00::/9")]
    [Arguments("fc00::/6")]
    [Arguments("::/1")]
    [Arguments("0.0.0.0/0")]
    [Arguments("::/0")]
    public void NeighboursOfLocalRangesAndTheWholeInternet_StayTooWideFromBothSources(string cidr)
    {
        SvoRayRuleWidth.IsTooWideIp(cidr).Should().BeTrue();
        SvoRayRuleWidth.IsTooWideIp(cidr, SvoRayRuleWidth.RuleSource.HappProfile).Should().BeTrue();
    }

    [Test]
    [Arguments("domain:ru")]
    [Arguments("domain:xn--p1ai")]
    [Arguments(".su")]
    [Arguments("regexp:\\.ru$")]
    [Arguments("keyword:ru")]
    public void JsonConfig_StillRefusesZones_HappKeepsThem(string entry)
    {
        SvoRayRuleWidth.IsTooWideDomain(entry).Should().BeTrue();
        SvoRayRuleWidth.IsTooWideDomain(entry, SvoRayRuleWidth.RuleSource.HappProfile).Should().BeFalse();
    }

    [Test]
    [Arguments("regexp:.")]
    [Arguments("regexp:.*")]
    [Arguments("keyword:.")]
    [Arguments("domain:")]
    [Arguments("geosite:")]
    public void MatchersForEveryName_AreRefusedFromBothSources(string entry)
    {
        SvoRayRuleWidth.IsTooWideDomain(entry).Should().BeTrue();
        SvoRayRuleWidth.IsTooWideDomain(entry, SvoRayRuleWidth.RuleSource.HappProfile).Should().BeTrue();
    }

    [Test]
    public void JsonConfigDirectRule_KeepsLocalRanges_AndStillDropsZones()
    {
        const string body = """
            { "inbounds": [ { "tag": "socks", "listen": "127.0.0.1", "port": 10808, "protocol": "socks" } ],
              "outbounds": [ { "tag": "proxy", "protocol": "vless", "settings": { "vnext": [ { "address": "203.0.113.10", "port": 443,
                "users": [ { "id": "00000000-0000-0000-0000-000000000001", "encryption": "none" } ] } ] } },
              { "tag": "direct", "protocol": "freedom" }, { "tag": "block", "protocol": "blackhole" } ],
              "routing": { "rules": [
                { "type": "field", "domain": ["domain:ru", "domain:bank.example"], "outboundTag": "direct" },
                { "type": "field", "ip": ["224.0.0.0/4", "fe80::/10", "fc00::/7", "0.0.0.0/0"], "outboundTag": "direct" }
              ] } }
            """;

        var profile = SvoRayServerRouting.Parse(SvoRayServerRouting.FromSubscription(null, null, body));

        profile.Should().NotBeNull();
        profile!.Rules.Should().HaveCount(2);
        profile.Rules[0].Domain.Should().Equal("domain:bank.example");
        profile.Rules[1].Ip.Should().Equal("224.0.0.0/4", "fe80::/10", "fc00::/7");
        SvoRayServerRouting.FromConfig(SvoRayConfigRouting.FromConfigBody(body))!.Dropped
            .Should().Contain("direct domain:ru").And.Contain("direct 0.0.0.0/0");
    }

    /// <summary>The kept zones and local ranges reach the config of both cores.</summary>
    [Test]
    [Arguments(ECoreType.Xray)]
    [Arguments(ECoreType.sing_box)]
    public void HappZonesAndLocalRanges_ShouldReachTheCoreConfig(ECoreType core)
    {
        var profile = HappProfile(
            "\"domain:ru\",\"domain:su\",\"domain:xn--p1ai\",\"geosite:category-ru\"",
            "\"geoip:ru\",\"224.0.0.0/4\",\"fe80::/10\",\"fc00::/7\",\"0.0.0.0/0\"");
        profile.Dropped.Should().ContainSingle().Which.Should().Be("direct 0.0.0.0/0");

        var inputs = new SvoRayRoutingInputs
        {
            ServerProfile = profile,
            GeoSiteTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "category-ru" },
            GeoIpTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ru" },
        };
        var rules = SvoRayRoutingHandler.BuildRules(new SvoRayItem { Mode = ESvoRayMode.Proxy, UseServerRouting = true }, inputs);
        var direct = rules.Where(r => r.OutboundTag == Global.DirectTag).ToList();
        direct.SelectMany(r => r.Domain ?? []).Should().Contain(["domain:ru", "domain:su", "domain:xn--p1ai"]);
        direct.SelectMany(r => r.Ip ?? []).Should().Contain(["224.0.0.0/4", "fe80::/10", "fc00::/7"])
            .And.NotContain("0.0.0.0/0");

        var config = CoreConfigTestFactory.CreateConfig(core);
        config.SvoRayItem = new SvoRayItem { Mode = ESvoRayMode.Proxy };
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = core == ECoreType.Xray
            ? CoreConfigTestFactory.CreateVmessNode(core)
            : CoreConfigTestFactory.CreateSocksNode(core);
        node.CoreType = core;
        var context = CoreConfigTestFactory.CreateContext(config, node, core);
        context.RoutingItem.RuleSet = JsonUtils.Serialize(rules, false);
        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue(result.Msg);
        var text = result.Data!.ToString()!;

        if (core == ECoreType.Xray)
        {
            text.Should().Contain("domain:ru").And.Contain("domain:su").And.Contain("domain:xn--p1ai")
                .And.Contain("geosite:category-ru").And.Contain("geoip:ru");
        }
        else
        {
            var root = (JsonNode.Parse(text) as JsonObject)!;
            var suffixes = root["route"]!["rules"]!.AsArray().OfType<JsonObject>()
                .SelectMany(r => (r["domain_suffix"] as JsonArray ?? []).Select(x => x!.ToString())).ToList();
            suffixes.Should().Contain(["ru", "su", "xn--p1ai"]);
        }
        text.Should().Contain("224.0.0.0/4").And.Contain("fe80::/10").And.Contain("fc00::/7");
    }
}
