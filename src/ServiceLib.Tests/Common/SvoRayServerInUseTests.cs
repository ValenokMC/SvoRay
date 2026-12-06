using ServiceLib.Common;
using ServiceLib.Enums;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// Which server a core with the automatic failover uses (<see cref="SvoRayServerInUse"/>): read
/// from Xray's access lines and from sing-box's Clash API, mapped to the subscription's servers.
/// </summary>
public class SvoRayServerInUseTests
{
    private static readonly Dictionary<string, string> XrayMembers = new()
    {
        [Global.ProxyTag] = "chosen", ["svoray-standby-1"] = "a", ["svoray-standby-2"] = "b",
    };

    private static readonly Dictionary<string, string> SingboxMembers = new()
    {
        ["proxy-1"] = "a", ["proxy-2"] = "b", ["proxy-3"] = "chosen",
    };

    [Test]
    public void Xray_AccessLines_ShowTheStandbyInUse()
    {
        var inUse = new SvoRayServerInUse();
        inUse.Start(ECoreType.Xray, XrayMembers, "chosen");

        inUse.InUseId.Should().Be("chosen", "until the core reports anything, the chosen server is taken to be in use");
        inUse.ObserveCoreLine("2026/12/06 10:00:00 from tcp:127.0.0.1:50000 accepted tcp:example.com:443 [socks >> proxy]")
            .Should().BeNull("the chosen server again is no change");
        inUse.ObserveCoreLine("2026/12/06 10:00:01 from tcp:127.0.0.1:50001 accepted tcp:example.com:443 [socks >> svoray-standby-2]")
            .Should().Be("b");
        inUse.StandbyInUseId.Should().Be("b");
        inUse.ObserveCoreLine("2026/12/06 10:00:02 from tcp:127.0.0.1:50002 accepted udp:192.0.2.1:53 [dns-in -> direct]")
            .Should().BeNull("a direct route says nothing about the server");
        inUse.ObserveCoreLine("2026/12/06 10:00:03 from tcp:127.0.0.1:50003 accepted tcp:example.org:443 [socks -> svoray-standby-2]")
            .Should().BeNull();
        inUse.ObserveCoreLine("2026/12/06 10:00:04 from tcp:127.0.0.1:50004 accepted tcp:example.org:443 [socks >> proxy]")
            .Should().Be("chosen", "Xray's balancer moves back to the chosen server by itself");
        inUse.StandbyInUseId.Should().BeNull();
    }

    [Test]
    public void Start_ForgetsWhatTheOldCoreReported()
    {
        var inUse = new SvoRayServerInUse();
        inUse.Start(ECoreType.Xray, XrayMembers, "chosen");
        inUse.Observe("svoray-standby-1");

        // SvoRay took the standby over: "proxy" is now that server.
        inUse.Start(ECoreType.Xray, new Dictionary<string, string>(XrayMembers) { [Global.ProxyTag] = "a" }, "a");

        inUse.InUseId.Should().Be("a");
        inUse.StandbyInUseId.Should().BeNull();
        inUse.Observe("svoray-standby-1").Should().BeNull("the standby is the chosen server now");
    }

    [Test]
    public void WithoutTheFailover_NothingIsReported()
    {
        var inUse = new SvoRayServerInUse();
        inUse.Start(ECoreType.sing_box, new Dictionary<string, string>(), "chosen");

        inUse.IsActive.Should().BeFalse();
        inUse.InUseId.Should().BeNull();
        inUse.Observe("proxy-1").Should().BeNull();
        inUse.ObserveCoreLine("accepted tcp:example.com:443 [socks >> proxy]").Should().BeNull();
    }

    [Test]
    public void SingboxLines_AreNotReadAsXrayAccessLines()
    {
        var inUse = new SvoRayServerInUse();
        inUse.Start(ECoreType.sing_box, SingboxMembers, "chosen");

        inUse.ObserveCoreLine("from tcp:127.0.0.1:1 accepted tcp:example.com:443 [socks >> proxy-1]").Should().BeNull();
        inUse.Stop();
        inUse.IsActive.Should().BeFalse();
    }

    [Test]
    public async Task Singbox_FollowsTheGroupThroughTheSelector()
    {
        var now = new Dictionary<string, string?>
        {
            [Global.ProxyTag] = SvoRayAutoFailover.SingboxSelectorTag,
            [SvoRayAutoFailover.SingboxSelectorTag] = "proxy-3",
        };
        Task<string?> NowOf(string tag) => Task.FromResult(now.GetValueOrDefault(tag));

        (await SvoRayAutoFailover.ResolveSingboxNowAsync(SingboxMembers, NowOf)).Should().Be("proxy-3");

        now[Global.ProxyTag] = "proxy-1";
        (await SvoRayAutoFailover.ResolveSingboxNowAsync(SingboxMembers, NowOf)).Should().Be("proxy-1");

        now[Global.ProxyTag] = null;
        (await SvoRayAutoFailover.ResolveSingboxNowAsync(SingboxMembers, NowOf)).Should().BeNull("the core did not answer");

        now[Global.ProxyTag] = Global.ProxyTag;
        (await SvoRayAutoFailover.ResolveSingboxNowAsync(SingboxMembers, NowOf)).Should().BeNull("a loop ends nowhere");

        now[Global.ProxyTag] = "direct";
        (await SvoRayAutoFailover.ResolveSingboxNowAsync(SingboxMembers, NowOf)).Should().BeNull();
    }

    [Test]
    public void ServerOf_MapsOnlyMembers()
    {
        SvoRayAutoFailover.ServerOf(XrayMembers, "svoray-standby-1").Should().Be("a");
        SvoRayAutoFailover.ServerOf(XrayMembers, "direct").Should().BeNull();
        SvoRayAutoFailover.ServerOf(XrayMembers, null).Should().BeNull();
    }

    [Test]
    public void StandbyTags_CountAsTheServerForTheTroubleDetector()
    {
        SvoRayCoreTrouble.IsProxyTag("svoray-standby-2").Should().BeTrue();
        SvoRayCoreTrouble.IsProxyTag(SvoRayAutoFailover.StandbyPrefix).Should().BeFalse();
        SvoRayCoreTrouble.XrayAccessOutbound("from tcp:127.0.0.1:1 accepted tcp:example.com:443 [socks >> svoray-standby-1]")
            .Should().Be("svoray-standby-1");
        SvoRayCoreTrouble.XrayAccessOutbound("[Warning] something else").Should().BeNull();
    }
}
