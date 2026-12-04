namespace ServiceLib.Tests.CoreConfig;

using System.Net;
using System.Text.Json.Nodes;
using AwesomeAssertions;

/// <summary>
/// The server's addresses in the core's DNS (one source of truth with the kill switch), the local
/// names' route to the router's DNS, and the resolver chain behind them.
/// </summary>
[NotInParallel([CoreConfigTestFactory.AppManagerConfigKey, "SvoRayKillSwitch"])]
public class SvoRayDnsFallbackTests
{
    private static readonly IPAddress ServerA = IPAddress.Parse("203.0.113.10");
    private static readonly IPAddress ServerB = IPAddress.Parse("203.0.113.11");
    private static readonly IPAddress Router = IPAddress.Parse("192.168.1.1");

    private static async Task Known(string host, params IPAddress[] addresses)
    {
        SvoRayServerAddresses.Reset();
        await SvoRayServerAddresses.ResolveAsync(host, _ => Task.FromResult(addresses), preferKnown: false);
    }

    private static void Cleanup()
    {
        SvoRayServerAddresses.Reset();
        SvoRayLocalNames.Set(null, []);
    }

    private static JsonNode XrayDns(ECoreType core = ECoreType.Xray)
    {
        var config = CoreConfigTestFactory.CreateConfig(core);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateVmessNode(core);
        var context = CoreConfigTestFactory.CreateContext(config, node, core);
        context.ProtectDomainList.Add("example.com");
        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        return JsonNode.Parse(result.Data!.ToString()!)!["dns"]!;
    }

    private static JsonNode SingboxDns()
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.sing_box);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var node = CoreConfigTestFactory.CreateSocksNode(ECoreType.sing_box);
        node.Address = "example.com";
        var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.sing_box);
        context.ProtectDomainList.Add("example.com");
        var result = new CoreConfigSingboxService(context).GenerateClientConfigContent();
        result.Success.Should().BeTrue($"ret msg: {result.Msg}");
        return JsonNode.Parse(result.Data!.ToString()!)!["dns"]!;
    }

    [Test]
    public async Task Xray_ServerDomain_ShouldGetHostsWithTheAddressesTheKillSwitchPermits()
    {
        try
        {
            await Known("example.com", ServerA, ServerB);

            var dns = XrayDns();

            var hosts = dns["hosts"]!["example.com"]!.AsArray().Select(item => item!.GetValue<string>()).ToList();
            hosts.Should().Equal(SvoRayServerAddresses.Current.Select(item => item.ToString()));
            hosts.Should().Equal("203.0.113.10", "203.0.113.11");
        }
        finally
        {
            Cleanup();
        }
    }

    [Test]
    public async Task Singbox_ServerDomain_ShouldGetHostsWithTheSameAddresses()
    {
        try
        {
            await Known("example.com", ServerA, ServerB);

            var dns = SingboxDns();

            var hostsServer = dns["servers"]!.AsArray().Single(item => item!["type"]!.GetValue<string>() == "hosts")!;
            hostsServer["predefined"]!["example.com"]!.AsArray()
                .Select(item => item!.GetValue<string>())
                .Should().Equal(SvoRayServerAddresses.Current.Select(item => item.ToString()));
        }
        finally
        {
            Cleanup();
        }
    }

    [Test]
    public async Task Hosts_ShouldNotLeakIntoTheSharedCommonHostsTable()
    {
        try
        {
            await Known("example.com", ServerA);
            var before = Global.PredefinedHosts.Count;

            _ = SingboxDns();

            Global.PredefinedHosts.Count.Should().Be(before);
            Global.PredefinedHosts.Should().NotContainKey("example.com");
        }
        finally
        {
            Cleanup();
        }
    }

    [Test]
    public void Xray_LocalNames_ShouldGoToTheGatewayDnsDirect()
    {
        try
        {
            SvoRayLocalNames.Set(Router, []);

            var dns = XrayDns();

            var server = dns["servers"]!.AsArray()
                .Single(item => item is JsonObject obj && obj["tag"]?.GetValue<string>() == "direct-dns-local")!;
            server["address"]!.GetValue<string>().Should().Be("192.168.1.1");
            var domains = server["domains"]!.AsArray().Select(item => item!.GetValue<string>()).ToList();
            domains.Should().Contain(["domain:lan", "domain:home.arpa", "domain:local", "domain:internal",
                "domain:localdomain", "regexp:^[^.]+$"]);
        }
        finally
        {
            Cleanup();
        }
    }

    [Test]
    public void Singbox_LocalNames_ShouldGoToTheGatewayDns()
    {
        try
        {
            SvoRayLocalNames.Set(Router, []);

            var dns = SingboxDns();

            var server = dns["servers"]!.AsArray()
                .Single(item => item!["tag"]!.GetValue<string>() == SvoRayLocalNames.DnsTag)!;
            server["server"]!.GetValue<string>().Should().Be("192.168.1.1");
            var rules = dns["rules"]!.AsArray()
                .Where(item => item!["server"]?.GetValue<string>() == SvoRayLocalNames.DnsTag)
                .ToList();
            rules.Should().HaveCount(2);
            rules[0]!["domain_suffix"]!.AsArray().Select(item => item!.GetValue<string>())
                .Should().Contain(["lan", "home.arpa", "local", "internal", "localdomain"]);
            rules[1]!["domain_regex"]!.AsArray()[0]!.GetValue<string>().Should().Be("^[^.]+$");
        }
        finally
        {
            Cleanup();
        }
    }

    [Test]
    public void NoGateway_ShouldAddNoLocalNamesServer()
    {
        SvoRayLocalNames.Set(null, []);

        XrayDns()["servers"]!.ToJsonString().Should().NotContain("direct-dns-local");
        SingboxDns()["servers"]!.ToJsonString().Should().NotContain(SvoRayLocalNames.DnsTag);
    }

    [Test]
    public void WinInetExceptions_ShouldCoverLocalNamesAndKeepTheUsersEntries()
    {
        var merged = SvoRayLocalNames.Merge("localhost;127.*;*.lan").Split(';');

        merged.Should().Contain(["localhost", "127.*", "*.lan", "*.local", "*.home.arpa", "*.internal", "*.localdomain"]);
        merged.Count(item => item == "*.lan").Should().Be(1);
    }

    [Test]
    public void DirectDnsList_ShouldPutPublicDohFirstThenTheNetworksDns()
    {
        try
        {
            SvoRayLocalNames.Set(Router, [Router, IPAddress.Parse("10.0.0.2")]);

            var list = SvoRayLocalNames.DirectDnsList().Split(',');

            list.Should().Equal("https://1.1.1.1/dns-query", "https://8.8.8.8/dns-query",
                "https://77.88.8.8/dns-query", "192.168.1.1", "10.0.0.2");
        }
        finally
        {
            Cleanup();
        }
    }

    [Test]
    public void UsableDns_ShouldDropLoopbackLinkLocalAndIPv6()
    {
        var usable = SvoRayLocalNames.UsableDns([
            IPAddress.Loopback, IPAddress.Parse("169.254.1.1"), IPAddress.Parse("fe80::1"),
            IPAddress.Parse("192.168.1.1"), IPAddress.Parse("192.168.1.1"), IPAddress.Parse("1.1.1.1"),
            IPAddress.Parse("9.9.9.9")]);

        usable.Select(item => item.ToString()).Should().Equal("192.168.1.1", "1.1.1.1");
    }

    [Test]
    public async Task Resolver_ShouldFallBackFromBlockedDohToTheSystem()
    {
        var asked = new List<string>();
        var found = await SvoRayDnsResolver.ResolveAsync(
            "vpn.example.com",
            _ =>
            {
                asked.Add("system");
                return Task.FromResult(new[] { ServerA });
            },
            (url, _) =>
            {
                asked.Add(url);
                throw new HttpRequestException("blocked");
            });

        found.Should().Equal(ServerA);
        asked.Should().Equal(SvoRayDnsResolver.DohServers.Append("system"));
    }

    [Test]
    public async Task Resolver_ShouldStopAtTheFirstAnswer()
    {
        var asked = 0;
        var found = await SvoRayDnsResolver.ResolveAsync(
            "vpn.example.com",
            _ => Task.FromResult<IPAddress[]>([]),
            (_, _) =>
            {
                asked++;
                return Task.FromResult(new[] { ServerB });
            });

        found.Should().Equal(ServerB);
        asked.Should().Be(1);
    }

    [Test]
    public async Task Resolver_ShouldAskTheNetworkFirstForRussianNames()
    {
        var asked = new List<string>();
        await SvoRayDnsResolver.ResolveAsync(
            "vpn.example.ru",
            _ =>
            {
                asked.Add("system");
                return Task.FromResult<IPAddress[]>([]);
            },
            (url, _) =>
            {
                asked.Add(url);
                return Task.FromResult<IPAddress[]>([]);
            });

        asked[0].Should().Be("system");
        asked.Should().HaveCount(4);
    }

    [Test]
    public async Task Resolver_ShouldReturnNothingWhenEveryResolverFails()
    {
        var found = await SvoRayDnsResolver.ResolveAsync(
            "vpn.example.com",
            _ => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException());

        found.Should().BeEmpty();
    }

    [Test]
    public void DohMessage_ShouldRoundTripAnAnswerWithCompressedNames()
    {
        var query = SvoRayDnsResolver.BuildQuery("vpn.example.com");
        query[^4..].Should().Equal(0, 1, 0, 1); // type A, class IN

        // Header (1 question, 1 answer), the question, then an answer pointing back at the name.
        var answer = new List<byte> { 0, 0, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0 };
        answer.AddRange(query.Skip(12));
        answer.AddRange([0xC0, 0x0C, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4, 203, 0, 113, 10]);

        SvoRayDnsResolver.ParseAnswer([.. answer]).Should().Equal(ServerA);
    }

    [Test]
    public void DohMessage_ShouldYieldNothingOnAnErrorCodeOrGarbage()
    {
        SvoRayDnsResolver.ParseAnswer([0, 0, 0x81, 0x83, 0, 1, 0, 0, 0, 0, 0, 0]).Should().BeEmpty();
        SvoRayDnsResolver.ParseAnswer([1, 2, 3]).Should().BeEmpty();
        SvoRayDnsResolver.ParseAnswer([0, 0, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0, 5, 1]).Should().BeEmpty();
    }
}
