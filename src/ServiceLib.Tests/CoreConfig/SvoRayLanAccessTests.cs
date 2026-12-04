using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Handler;
using ServiceLib.Models;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// "Access from the local network": only a port of its own with a login, never the main port on
/// every address, never on a Public network, and never through to this computer itself.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayLanAccessTests
{
    private const string HostAddress = "192.0.2.10";
    private const int LanPort = 10808 + 2;

    [Test]
    public void EnsureCredentials_ShouldNeverLeaveLanAccessWithoutAPassword()
    {
        var inbound = new InItem { LocalPort = 10808, AllowLANConn = true };

        SvoRayLanAccess.EnsureCredentials(inbound).Should().BeTrue();

        inbound.NewPort4LAN.Should().BeTrue();
        inbound.User.Should().Be(SvoRayLanAccess.DefaultUser);
        inbound.Pass.Should().HaveLength(SvoRayLanAccess.PasswordLength);
        SvoRayLanAccess.HasCredentials(inbound).Should().BeTrue();
        // Already complete: nothing changes, the password stays.
        var pass = inbound.Pass;
        SvoRayLanAccess.EnsureCredentials(inbound).Should().BeFalse();
        inbound.Pass.Should().Be(pass);
    }

    [Test]
    public void EnsureCredentials_ShouldLeaveSwitchedOffLanAccessAlone()
    {
        var inbound = new InItem { LocalPort = 10808 };

        SvoRayLanAccess.EnsureCredentials(inbound).Should().BeFalse();

        inbound.Pass.Should().BeNull();
        inbound.NewPort4LAN.Should().BeFalse();
    }

    [Test]
    public void GeneratePassword_ShouldBeRandom()
    {
        var passwords = Enumerable.Range(0, 20).Select(_ => SvoRayLanAccess.GeneratePassword()).ToList();

        passwords.Distinct().Should().HaveCount(20);
        passwords.Should().OnlyContain(p => p.Length == SvoRayLanAccess.PasswordLength && p.All(char.IsLetterOrDigit));
    }

    [Test]
    public void Migration_ShouldMoveAnOpenLanPortBehindAPasswordAndSayItOnce()
    {
        // An earlier config: LAN access on the main port, no login.
        var config = CoreConfigTestFactory.CreateConfig();
        config.GuiItem = new();
        config.SvoRayItem = new();
        config.Inbound[0].AllowLANConn = true;
        config.Inbound[0].NewPort4LAN = false;

        ConfigHandler.MigrateSvoRayItem(config);

        config.Inbound[0].NewPort4LAN.Should().BeTrue();
        SvoRayLanAccess.HasCredentials(config.Inbound[0]).Should().BeTrue();
        config.SvoRayItem.LanAccessNoticePending.Should().BeTrue();

        // Shown and cleared by the window: the next start leaves it and the password alone.
        var pass = config.Inbound[0].Pass;
        config.SvoRayItem.LanAccessNoticePending = false;
        ConfigHandler.MigrateSvoRayItem(config);
        config.SvoRayItem.LanAccessNoticePending.Should().BeFalse();
        config.Inbound[0].Pass.Should().Be(pass);
    }

    [Test]
    public void Migration_ShouldNotBotherUsersWithoutLanAccess()
    {
        var config = CoreConfigTestFactory.CreateConfig();
        config.GuiItem = new();
        config.SvoRayItem = new();

        ConfigHandler.MigrateSvoRayItem(config);

        config.SvoRayItem.LanAccessNoticePending.Should().BeFalse();
        config.Inbound[0].Pass.Should().BeNull();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void Xray_ShouldOpenOnlyAPasswordPortThatCannotReachThisComputer(bool tun)
    {
        var cfg = JsonUtils.Deserialize<V2rayConfig>(Generate(ECoreType.Xray, tun, lanOn: true))!;

        cfg.inbounds.Where(i => i.tag != SvoRayLanAccess.InboundTag && i.protocol != "tun")
            .Should().OnlyContain(i => i.listen == Global.Loopback);
        var lan = cfg.inbounds.Single(i => i.tag == SvoRayLanAccess.InboundTag);
        lan.port.Should().Be(LanPort);
        lan.settings.auth.Should().Be("password");
        lan.settings.accounts.Should().ContainSingle(a => a.user == "user" && a.pass == "secret-pass");

        // Ahead of every rule that could match the LAN port's traffic: only rules for other
        // inbounds (the DNS module's) may come first.
        var rules = cfg.routing.rules;
        var first = rules.FindIndex(r => r.inboundTag?.Contains(SvoRayLanAccess.InboundTag) == true);
        rules.Take(first).Should().OnlyContain(r => r.inboundTag != null && !r.inboundTag.Contains(SvoRayLanAccess.InboundTag));
        rules[first].outboundTag.Should().Be(Global.BlockTag);
        rules[first].ip.Should().Contain(["127.0.0.0/8", "::1/128", $"{HostAddress}/32"]);
        rules[first + 1].inboundTag.Should().Equal(SvoRayLanAccess.InboundTag);
        rules[first + 1].domain.Should().Contain("domain:localhost");
        rules[first + 1].outboundTag.Should().Be(Global.BlockTag);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void Singbox_ShouldOpenOnlyAPasswordPortThatCannotReachThisComputer(bool tun)
    {
        var cfg = JsonUtils.Deserialize<SingboxConfig>(Generate(ECoreType.sing_box, tun, lanOn: true))!;

        cfg.inbounds.Where(i => i.tag != SvoRayLanAccess.InboundTag && i.type != "tun")
            .Should().OnlyContain(i => i.listen == Global.Loopback);
        var lan = cfg.inbounds.Single(i => i.tag == SvoRayLanAccess.InboundTag);
        lan.listen_port.Should().Be(LanPort);
        lan.users.Should().ContainSingle(u => u.username == "user" && u.password == "secret-pass");

        var first = cfg.route.rules[0];
        first.inbound.Should().Equal(SvoRayLanAccess.InboundTag);
        first.action.Should().Be("reject");
        first.ip_cidr.Should().Contain(["127.0.0.0/8", "::1/128", $"{HostAddress}/32"]);
        first.domain.Should().Contain("localhost");
    }

    [Test]
    [Arguments(ECoreType.Xray)]
    [Arguments(ECoreType.sing_box)]
    public void LanAccess_ShouldStayClosedWithoutAPasswordOrOnAPublicNetwork(ECoreType core)
    {
        foreach (var json in new[]
                 {
                     Generate(core, false, lanOn: true, pass: ""),
                     Generate(core, false, lanOn: true, publicNetwork: true),
                 })
        {
            json.Should().NotContain("0.0.0.0\"");
            json.Should().NotContain($"\"{SvoRayLanAccess.InboundTag}\"");
        }
    }

    [Test]
    [Arguments(ECoreType.Xray)]
    [Arguments(ECoreType.sing_box)]
    public void LanAccessOff_ShouldAddNothing(ECoreType core)
    {
        var json = Generate(core, false, lanOn: false);

        json.Should().NotContain("0.0.0.0\"");
        json.Should().NotContain($"\"{SvoRayLanAccess.InboundTag}\"");
    }

    [Test]
    public void BlockedAddresses_ShouldTakeSingleAddressesWithoutScope()
    {
        SvoRayLanAccess.BlockedAddresses(["fe80::1%12", "192.0.2.1", "not an address"], ["172.18.0.1/30", null])
            .Should().Contain(["fe80::1/128", "192.0.2.1/32", "172.18.0.1/32", "127.0.0.0/8", "::1/128"])
            .And.NotContain(a => a.Contains('%') || a.Contains("not"));
    }

    [Test]
    public void NetworkList_ShouldBeReadableOnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var categories = SvoRayNetworkList.ReadInternetCategories(_ => false);

        categories.Should().OnlyContain(c => c >= 0 && c <= 2);
    }

    private static string Generate(ECoreType core, bool tun, bool lanOn, string pass = "secret-pass", bool publicNetwork = false)
    {
        var config = CoreConfigTestFactory.CreateConfigWithTun(core, false);
        config.TunModeItem.EnableTun = tun;
        var inbound = config.Inbound[0];
        inbound.AllowLANConn = lanOn;
        inbound.NewPort4LAN = true;
        inbound.User = "user";
        inbound.Pass = pass;
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var context = CoreConfigTestFactory.CreateContext(config, CoreConfigTestFactory.CreateVmessNode(core), core) with
        {
            IsPublicNetwork = publicNetwork,
            HostAddresses = [HostAddress],
        };

        var result = core == ECoreType.Xray
            ? new CoreConfigV2rayService(context).GenerateClientConfigContent()
            : new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue(result.Msg);
        return result.Data!.ToString()!;
    }
}
