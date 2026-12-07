namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The Network and Bypass pages: their catalog entries, the choices they offer and the checks
/// they run. The pages live in the WPF app, which this project cannot reference, so their keys
/// are read from the source, as SvoRaySettingsCatalogTests reads PrepareAsync.
/// </summary>
public class SvoRayNetworkPagesTests
{
    private static readonly string[] PageFiles = ["NetworkPage", "BypassPage"];

    private static string Key(string item, string property) => SvoRaySettingsCatalog.KeyOf(item, property);

    [Test]
    public void EveryKeyThePagesBind_ShouldBeInTheCatalogAndInTheirBinder()
    {
        foreach (var page in PageFiles)
        {
            var (xaml, code) = ReadPage(page);
            var bound = BoundKeys(xaml);
            var declared = DeclaredKeys(code);

            bound.Should().NotBeEmpty();
            declared.Should().Contain(bound, $"{page} binds only the keys it passes to BindSettings");
            foreach (var key in declared)
            {
                SvoRaySettingsCatalog.TryGet(key, out _).Should().BeTrue($"{page} binds {key}, which must be in the catalog");
            }
        }
    }

    [Test]
    public void FieldsSvoRaySetsOnConnect_ShouldOnlyBeShownInReadOnlyRows()
    {
        foreach (var page in PageFiles)
        {
            var (xaml, _) = ReadPage(page);
            // Each start tag that binds a setting: the element and what it binds.
            foreach (Match tag in Regex.Matches(xaml, @"<[\w:]+\b[^>]*Settings\[[^\]]+\][^>]*>"))
            {
                foreach (var key in BoundKeys(tag.Value).Where(SvoRaySettingsCatalog.IsReadOnly))
                {
                    tag.Value.Should().Contain("ReadOnly}", $"{page} shows {key}, which SvoRay sets on connect, so it must be a read-only row");
                    tag.Value.Should().Contain("Content=\"{Binding Settings[", $"{key} is shown, never edited");
                }
            }
        }
    }

    [Test]
    public void TheNetworkPage_ShouldShowEveryFieldPrepareAsyncWrites()
    {
        var (xaml, _) = ReadPage("NetworkPage");

        BoundKeys(xaml).Should().Contain(SvoRaySettingsCatalog.WrittenOnConnect,
            "what SvoRay sets on connect is shown read-only rather than hidden, so the user sees why an edit would not stick");
    }

    [Test]
    public void NetworkAndBypassSettings_ShouldHaveTheLevelsOfThePlan()
    {
        // Basic (plan 2.5, 2.6)
        string[] basic =
        [
            Key(nameof(Config.Inbound), nameof(InItem.LocalPort)),
            Key(nameof(Config.SystemProxyItem), nameof(SystemProxyItem.NotProxyLocalAddress)),
            Key(nameof(Config.SystemProxyItem), nameof(SystemProxyItem.SystemProxyExceptions)),
            Key(nameof(Config.Inbound), nameof(InItem.AllowLANConn)),
            Key(nameof(Config.Inbound), nameof(InItem.NewPort4LAN)),
            Key(nameof(Config.Inbound), nameof(InItem.User)),
            Key(nameof(Config.Inbound), nameof(InItem.Pass)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.UseSystemHosts)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.BlockAAAAQuery)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.Hosts)),
            Key(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.EnableFragment)),
            Key(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.DefFingerprint)),
        ];
        // For experts
        string[] expert =
        [
            Key(nameof(Config.Inbound), nameof(InItem.SecondLocalPortEnabled)),
            Key(nameof(Config.SystemProxyItem), nameof(SystemProxyItem.CustomSystemProxyPacPath)),
            Key(nameof(Config.SystemProxyItem), nameof(SystemProxyItem.SystemProxyAdvancedProtocol)),
            Key(nameof(Config.TunModeItem), nameof(TunModeItem.IcmpRouting)),
            Key(nameof(Config.TunModeItem), nameof(TunModeItem.IPv4Address)),
            Key(nameof(Config.TunModeItem), nameof(TunModeItem.IPv6Address)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.Strategy4Freedom)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.Strategy4Proxy)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.Strategy4ProxyDial)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.ParallelQuery)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.ServeStale)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.EnableHappyEyeballs)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.FakeIP)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.FakeIPRange)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.BlockBindingQuery)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.DirectExpectedIPs)),
            Key(nameof(Config.SimpleDNSItem), nameof(SimpleDNSItem.AddCommonHosts)),
            Key(nameof(Config.Inbound), nameof(InItem.UdpEnabled)),
            Key(nameof(Config.Inbound), nameof(InItem.SniffingEnabled)),
            Key(nameof(Config.Inbound), nameof(InItem.DestOverride)),
            Key(nameof(Config.Inbound), nameof(InItem.RouteOnly)),
            Key(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Packets)),
            Key(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Lengths)),
            Key(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Delays)),
            Key(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.MaxSplit)),
            Key(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.EnableFinalFragment)),
            Key(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.DefUserAgent)),
            Key(nameof(Config.Mux4RayItem), nameof(Mux4RayItem.Concurrency)),
            Key(nameof(Config.Mux4RayItem), nameof(Mux4RayItem.XudpConcurrency)),
            Key(nameof(Config.Mux4RayItem), nameof(Mux4RayItem.XudpProxyUDP443)),
            Key(nameof(Config.Mux4SboxItem), nameof(Mux4SboxItem.Protocol)),
            Key(nameof(Config.HysteriaItem), nameof(HysteriaItem.UpMbps)),
            Key(nameof(Config.HysteriaItem), nameof(HysteriaItem.DownMbps)),
            Key(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.LogEnabled)),
            Key(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.Loglevel)),
            Key(nameof(Config.CoreBasicItem), nameof(CoreBasicItem.EnableCacheFile4Sbox)),
        ];

        foreach (var key in basic)
        {
            var setting = SvoRaySettingsCatalog.Get(key);
            setting.Level.Should().Be(ESvoRaySettingLevel.Basic, key);
            setting.IsEditable.Should().BeTrue(key);
            setting.ReloadsCore.Should().BeTrue($"{key} is read by the core or the system proxy, which a reload sets again");
        }
        foreach (var key in expert)
        {
            var setting = SvoRaySettingsCatalog.Get(key);
            setting.Level.Should().Be(ESvoRaySettingLevel.Expert, key);
            setting.IsEditable.Should().BeTrue(key);
            setting.ReloadsCore.Should().BeTrue(key);
        }
    }

    [Test]
    public void FragmentLengthsAndDelays_ShouldBeTheListsTheCoreReads()
    {
        // Length and Interval are kept only to migrate an old config; the core reads the lists.
        SvoRaySettingsCatalog.TryGet(Key(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Length)), out _).Should().BeFalse();
        SvoRaySettingsCatalog.TryGet(Key(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Interval)), out _).Should().BeFalse();
        SvoRaySettingsCatalog.TryGet(Key(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Lengths)), out _).Should().BeTrue();
        SvoRaySettingsCatalog.TryGet(Key(nameof(Config.Fragment4RayItem), nameof(Fragment4RayItem.Delays)), out _).Should().BeTrue();
    }

    [Test]
    public void TheKillSwitch_ShouldNotBeACatalogSetting()
    {
        // The page flips the home screen's switch, whose handler also puts the filters up or down;
        // a plain write through the save bar would skip that.
        SvoRaySettingsCatalog.TryGet(Key(nameof(Config.SvoRayItem), nameof(SvoRayItem.KillSwitch)), out _).Should().BeFalse();
    }

    [Test]
    public void SshToTheServer_ShouldBeForExpertsAndOffByDefault()
    {
        // The kill switch's own refresh reads it every 2 s, so a save needs no reload of the core.
        var setting = SvoRaySettingsCatalog.Get(Key(nameof(Config.SvoRayItem), nameof(SvoRayItem.KillSwitchServerSsh)));
        setting.Level.Should().Be(ESvoRaySettingLevel.Expert);
        setting.IsEditable.Should().BeTrue();
        setting.ReloadsCore.Should().BeFalse();
        new SvoRayItem().KillSwitchServerSsh.Should().BeFalse();
    }

    [Test]
    public void ChineseResolvers_ShouldBeLeftOutOfThePresets()
    {
        SvoRayNetworkOptions.OutboundDnsAddresses.Where(SvoRayNetworkOptions.IsChineseResolver).Should().BeEmpty();
        SvoRayNetworkOptions.OutboundDnsAddresses.Should().Contain("localhost");
        SvoRayNetworkOptions.WithoutChineseResolvers(Global.DomainDirectDNSAddress).Should().Equal("localhost");
        SvoRayNetworkOptions.WithoutChineseResolvers(Global.DomainRemoteDNSAddress).Should().Equal(Global.DomainRemoteDNSAddress,
            "the remote presets are not Chinese and all stay");

        SvoRayNetworkOptions.IsChineseResolver("119.29.29.29,223.5.5.5,https://doh.pub/dns-query").Should().BeTrue();
        SvoRayNetworkOptions.IsChineseResolver("https://dns.alidns.com/dns-query").Should().BeTrue();
        SvoRayNetworkOptions.IsChineseResolver("https://1.1.1.1/dns-query").Should().BeFalse();
        SvoRayNetworkOptions.IsChineseResolver(null).Should().BeFalse();
    }

    [Test]
    public void TheChinaCheck_ShouldBeLeftOutOfExpectedIPs()
    {
        SvoRayNetworkOptions.ExpectedIPs.Should().NotContain("geoip:cn");
        SvoRayNetworkOptions.ExpectedIPs.Should().Contain("geoip:ru");
        SvoRayNetworkOptions.ExpectedIPs.Should().HaveCount(Global.ExpectedIPs.Count - 1, "only the China entry goes");
    }

    [Test]
    public void TheOtherLists_ShouldBeTheOldWindowsLists()
    {
        SvoRayNetworkOptions.DomainStrategies.Should().Equal(Global.DomainStrategy);
        SvoRayNetworkOptions.DomainStrategiesSingbox.Should().Equal(Global.DomainStrategies4Sbox);
        SvoRayNetworkOptions.SystemProxyProtocols.Should().Equal(Global.IEProxyProtocols);
        SvoRayNetworkOptions.TunIcmpRoutingPolicies.Should().Equal(Global.TunIcmpRoutingPolicies);
        SvoRayNetworkOptions.TunIPv4Addresses.Should().Equal(Global.TunIPv4Address);
        SvoRayNetworkOptions.TunIPv6Addresses.Should().Equal(Global.TunIPv6Address);
        SvoRayNetworkOptions.FakeIPRanges.Should().Equal(Global.FakeIPRanges);
        SvoRayNetworkOptions.Fingerprints.Should().Equal(Global.Fingerprints);
        SvoRayNetworkOptions.UserAgents.Should().Equal(Global.UserAgent);
        SvoRayNetworkOptions.FragmentPackets.Should().Equal(Global.FragmentPacketsOptions);
        SvoRayNetworkOptions.SingboxMuxProtocols.Should().Equal(Global.SingboxMuxs);
        SvoRayNetworkOptions.SniffingProtocols.Should().Equal(Global.destOverrideProtocols);
        SvoRayNetworkOptions.XudpProxyUDP443Policies.Should().Contain(["reject", "skip"]);
    }

    [Test]
    [Arguments("50-100", "10-20", "", true)]
    [Arguments("50-100,1-5", "10", "100-200", true)]
    [Arguments("50-", "10-20", "", false)]
    [Arguments("50-100", "x", "", false)]
    [Arguments("50-100", "10-20", "a", false)]
    public void FragmentCheck_ShouldMatchTheOldWindow(string lengths, string delays, string maxSplit, bool valid)
    {
        SvoRayNetworkOptions.IsValidFragment(Utils.String2List(lengths), Utils.String2List(delays), maxSplit).Should().Be(valid);
    }

    [Test]
    public void FragmentCheck_ShouldTakeNoListsAsValid()
    {
        SvoRayNetworkOptions.IsValidFragment(null, null, null).Should().BeTrue();
    }

    [Test]
    public void LocalPort_ShouldBeAPortNumber()
    {
        SvoRayNetworkOptions.IsValidLocalPort(10808).Should().BeTrue();
        SvoRayNetworkOptions.IsValidLocalPort(0).Should().BeFalse();
        SvoRayNetworkOptions.IsValidLocalPort(-1).Should().BeFalse();
        SvoRayNetworkOptions.IsValidLocalPort(Global.MaxPort).Should().BeFalse();
    }

    [Test]
    public void MuxLimits_ShouldBeEmptyOrPositive()
    {
        SvoRayNetworkOptions.IsValidMuxConcurrency(8).Should().BeTrue();
        SvoRayNetworkOptions.IsValidMuxConcurrency(null).Should().BeTrue("empty keeps Xray's default");
        SvoRayNetworkOptions.IsValidMuxConcurrency(0).Should().BeFalse();
        SvoRayNetworkOptions.IsValidMuxConcurrency(-1).Should().BeFalse();
    }

    [Test]
    public void HysteriaSpeeds_ShouldNotBeNegative()
    {
        SvoRayNetworkOptions.IsValidBandwidth(0).Should().BeTrue("zero leaves the speed unset");
        SvoRayNetworkOptions.IsValidBandwidth(100).Should().BeTrue();
        SvoRayNetworkOptions.IsValidBandwidth(-5).Should().BeFalse();
    }

    [Test]
    [Arguments(1, true)]
    [Arguments(65535, true)]
    [Arguments(65536, false)]
    public void LocalPort_ShouldBeWithinThePortRange(int port, bool valid)
    {
        SvoRayNetworkOptions.IsValidLocalPort(port).Should().Be(valid);
    }

    [Test]
    public void SniffingTypes_ShouldSwitchOneAndKeepTheOrderAndUnknownOnes()
    {
        SvoRayNetworkOptions.WithSniffingProtocol(["tls"], "http", on: true).Should().Equal("http", "tls");
        SvoRayNetworkOptions.WithSniffingProtocol(["http", "tls"], "http", on: false).Should().Equal("tls");
        SvoRayNetworkOptions.WithSniffingProtocol(["fakedns", "http"], "quic", on: true).Should().Equal("http", "quic", "fakedns");
        SvoRayNetworkOptions.WithSniffingProtocol(null, "tls", on: true).Should().Equal("tls");
        SvoRayNetworkOptions.WithSniffingProtocol(["http"], "http", on: false).Should().BeEmpty();
    }

    [Test]
    public void CustomDns_ShouldTrackChangesAndDiscardThem()
    {
        var edit = new SvoRayCustomDnsEdit(ECoreType.Xray);
        edit.Load(new DNSItem { CoreType = ECoreType.Xray, Enabled = false, NormalDNS = "{\"servers\":[\"1.1.1.1\"]}" });
        edit.HasChanges.Should().BeFalse();

        edit.Enabled = true;
        edit.HasChanges.Should().BeTrue();

        edit.Discard();
        edit.HasChanges.Should().BeFalse();
        edit.Enabled.Should().BeFalse();
    }

    [Test]
    public void CustomDns_ShouldKeepUnsavedEditsWhenLoadedAgain()
    {
        var edit = new SvoRayCustomDnsEdit(ECoreType.sing_box);
        edit.Load(null);
        edit.DomainDNSAddress = "localhost";

        edit.Load(new DNSItem { CoreType = ECoreType.sing_box, DomainStrategy4Freedom = "prefer_ipv4" });

        edit.DomainDNSAddress.Should().Be("localhost");
        edit.HasChanges.Should().BeTrue();
    }

    [Test]
    public void CustomDns_ShouldWriteTheRowAndSettle()
    {
        var edit = new SvoRayCustomDnsEdit(ECoreType.Xray);
        edit.Load(null);
        edit.Enabled = true;
        edit.UseSystemHosts = true;
        edit.DomainStrategy4Freedom = "UseIP";
        edit.DomainDNSAddress = "localhost";
        edit.NormalDNS = "{\"servers\":[\"1.1.1.1\"]}";

        var item = new DNSItem();
        edit.Write(item);
        edit.HasChanges.Should().BeTrue("nothing is stored until Commit");
        edit.Commit();

        item.CoreType.Should().Be(ECoreType.Xray);
        item.Enabled.Should().BeTrue();
        item.UseSystemHosts.Should().BeTrue();
        item.DomainStrategy4Freedom.Should().Be("UseIP");
        item.DomainDNSAddress.Should().Be("localhost");
        item.NormalDNS.Should().Be("{\"servers\":[\"1.1.1.1\"]}");
        item.TunDNS.Should().BeEmpty();
        edit.HasChanges.Should().BeFalse();
    }

    [Test]
    public void CustomDns_ShouldStoreSingboxDnsNormalised()
    {
        var edit = new SvoRayCustomDnsEdit(ECoreType.sing_box);
        edit.Load(null);
        edit.NormalDNS = "{\"servers\":[{\"type\":\"udp\",\"tag\":\"remote\",\"server\":\"1.1.1.1\"}]}";

        var item = new DNSItem();
        edit.Write(item);
        edit.Commit();

        item.NormalDNS.Should().Contain("\"type\": \"udp\"");
        item.TunDNS.Should().BeEmpty("an empty field stays empty, not \"null\"");
        edit.HasChanges.Should().BeFalse("the page shows what was stored, normalised");
    }

    [Test]
    public void CustomDns_ShouldKeepItsChangesWhenTheStoreFails()
    {
        var edit = new SvoRayCustomDnsEdit(ECoreType.Xray);
        edit.Load(new DNSItem { CoreType = ECoreType.Xray });
        edit.Enabled = true;

        edit.Write(new DNSItem());
        // SaveDNSItems failed: no Commit.

        edit.HasChanges.Should().BeTrue();
        edit.Enabled.Should().BeTrue();
        edit.Discard();
        edit.Enabled.Should().BeFalse("the stored row was never replaced");
    }

    [Test]
    public void CustomDns_ShouldKeepAnEditMadeWhileStoring()
    {
        var edit = new SvoRayCustomDnsEdit(ECoreType.Xray);
        edit.Load(null);
        edit.Enabled = true;
        edit.Write(new DNSItem());

        edit.DomainDNSAddress = "localhost";
        edit.Commit();

        edit.Enabled.Should().BeTrue();
        edit.DomainDNSAddress.Should().Be("localhost");
        edit.HasChanges.Should().BeTrue("the later edit is not stored yet");
    }

    [Test]
    public void CustomDns_CommitWithoutWrite_ShouldThrow()
    {
        var edit = new SvoRayCustomDnsEdit(ECoreType.Xray);

        edit.Invoking(it => it.Commit()).Should().Throw<InvalidOperationException>();
    }

    [Test]
    [Arguments("", true)]
    [Arguments("{\"servers\":[\"1.1.1.1\"]}", true)]
    [Arguments("1.1.1.1", true)]
    [Arguments("{\"hosts\":{}}", false)]
    [Arguments("{ broken", false)]
    public void XrayDns_ShouldBeCheckedAsTheOldWindowDid(string text, bool valid)
    {
        SvoRayCustomDnsEdit.IsValidXrayDns(text).Should().Be(valid);
    }

    [Test]
    [Arguments("", true)]
    [Arguments("{\"servers\":[{\"type\":\"udp\",\"server\":\"1.1.1.1\"}]}", true)]
    [Arguments("{\"servers\":[{\"server\":\"1.1.1.1\"}]}", false)]
    [Arguments("{\"servers\":[]}", false)]
    [Arguments("not json", false)]
    public void SingboxDns_ShouldBeCheckedAsTheOldWindowDid(string text, bool valid)
    {
        SvoRayCustomDnsEdit.IsValidSingboxDns(text).Should().Be(valid);
    }

    [Test]
    public void CustomDns_ShouldExistOnlyForXrayAndSingbox()
    {
        var act = () => new SvoRayCustomDnsEdit(ECoreType.hysteria2);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static (string Xaml, string Code) ReadPage(string name)
    {
        var dir = Path.GetDirectoryName(FindRepoFile("src", "v2rayN", "Views", "SvoRay", $"{name}.xaml"))!;
        return (File.ReadAllText(Path.Combine(dir, $"{name}.xaml")), File.ReadAllText(Path.Combine(dir, $"{name}.xaml.cs")));
    }

    /// <summary>The catalog keys a XAML text binds: Settings[Item.Property].</summary>
    private static List<string> BoundKeys(string xaml)
        => Regex.Matches(xaml, @"Settings\[(\w+\.\w+)\]").Select(match => match.Groups[1].Value).Distinct().ToList();

    /// <summary>The keys a page passes to BindSettings, literals and its key constants.</summary>
    private static List<string> DeclaredKeys(string code)
    {
        var start = code.IndexOf("BindSettings(", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, "the page binds its settings with BindSettings");
        var end = code.IndexOf(");", start, StringComparison.Ordinal);
        var call = code[start..end];
        var constants = Regex.Matches(code, @"const string (\w+) = ""(\w+\.\w+)"";")
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
        var literals = Regex.Matches(call, @"""(\w+\.\w+)""").Select(match => match.Groups[1].Value);
        var named = Regex.Matches(call, @"\b([A-Z]\w*Key)\b").Select(match => constants[match.Groups[1].Value]);
        return literals.Concat(named).Distinct().ToList();
    }

    private static string FindRepoFile(params string[] parts)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine([dir.FullName, .. parts]);
            if (File.Exists(path))
            {
                return path;
            }
        }
        throw new FileNotFoundException($"{Path.Combine(parts)} not found above {AppContext.BaseDirectory}");
    }
}
