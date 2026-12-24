namespace ServiceLib.Tests.CoreConfig;

using AwesomeAssertions;

public class SvoRayCoreJsonTests
{
    [Test]
    public void V2fly_ShouldNormalizeBothSingleOutboundAndFullConfig()
    {
        const string outbound = """{"protocol":"trojan","settings":{"servers":[{"address":"example.com","port":443}]}}""";
        const string expected = """{"protocol":"trojan","settings":{"address":"example.com","port":443}}""";
        var single = SvoRayCoreJson.SanitizeOutboundText(outbound, ECoreType.v2fly);
        var full = SvoRayCoreJson.SanitizeFullConfigText("{\"outbounds\":[" + outbound + "]}", ECoreType.v2fly);
        JsonNode.DeepEquals(JsonNode.Parse(single!), JsonNode.Parse(expected)).Should().BeTrue();
        JsonNode.DeepEquals(JsonNode.Parse(full!)!["outbounds"]![0], JsonNode.Parse(expected)).Should().BeTrue();
    }

    [Test]
    public void FullConfig_ShouldNormalizeEverySupportedOutboundAndPreferFlatFields()
    {
        const string input = """
            {"outbounds":[
              {"protocol":"VLeSs","settings":{"address":"flat","multiplex":true,"vnext":[
                {"address":"nested","port":443,"users":[{"id":"a","level":2,"email":"b","flow":"c",
                  "reverse":{"tag":"r","keyFile":"blocked"},"seed":"s","testpre":1,"testseed":2,"extra":true}]}]}},
              {"protocol":"HTTP","settings":{"headers":{"X":"flat"},"servers":[{"headers":{"X":"nested"},"port":80}]}},
              {"protocol":"dns","settings":{"servers":[]}}
            ]}
            """;
        const string expected = """
            [{"protocol":"VLeSs","settings":{"address":"flat","multiplex":true,"port":443,"id":"a","level":2,
              "email":"b","flow":"c","reverse":{"tag":"r"},"seed":"s","testpre":1,"testseed":2}},
             {"protocol":"HTTP","settings":{"headers":{"X":"flat"},"port":80}},
             {"protocol":"dns","settings":{"servers":[]}}]
            """;
        var result = SvoRayCoreJson.SanitizeFullConfigText(input, ECoreType.Xray);
        JsonNode.DeepEquals(JsonNode.Parse(result!)!["outbounds"], JsonNode.Parse(expected)).Should().BeTrue();
    }

    [Test]
    [Arguments("vmess", "vnext", "null")]
    [Arguments("trojan", "servers", "[]")]
    public void EmptyLegacyKey_ShouldDisappear(string protocol, string key, string legacy)
    {
        var settings = new JsonObject { ["address"] = "flat", [key] = JsonNode.Parse(legacy) };
        var outbound = new JsonObject { ["protocol"] = protocol, ["settings"] = settings };
        var result = SvoRayCoreJson.SanitizeOutbound(outbound, ECoreType.Xray)!;
        result["settings"]!.AsObject().ContainsKey(key).Should().BeFalse();
        result["settings"]!["address"]!.ToString().Should().Be("flat");
    }

    [Test]
    [Arguments("""{"protocol":"vmess","settings":{"vnext":[{"port":1},{"port":2}]}}""")]
    [Arguments("""{"protocol":"socks","settings":{"servers":[{"port":1,"users":[{},{}]}]}}""")]
    [Arguments("""{"protocol":"http","settings":{"servers":[{"users":"invalid"}]}}""")]
    [Arguments("""{"protocol":"vless","settings":{"vnext":[null]}}""")]
    [Arguments("""{"protocol":"trojan","settings":{"address":"flat","port":443}}""")]
    public void AmbiguousMalformedOrFlatOutbound_ShouldRemainIntact(string text)
    {
        var result = SvoRayCoreJson.SanitizeOutboundText(text, ECoreType.Xray);
        JsonNode.DeepEquals(JsonNode.Parse(result!), JsonNode.Parse(text)).Should().BeTrue();
    }

    [Test]
    public void SingboxFullConfig_ShouldLeaveSettingsAlone()
    {
        const string text = """{"outbounds":[{"type":"http","protocol":"http","settings":{"servers":[]}}]}""";
        var result = SvoRayCoreJson.SanitizeFullConfigText(text, ECoreType.sing_box);
        JsonNode.DeepEquals(JsonNode.Parse(result!)!["outbounds"], JsonNode.Parse(text)!["outbounds"]).Should().BeTrue();
    }
}
