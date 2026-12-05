using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Manager;
using ServiceLib.Models;
using ServiceLib.Services.CoreConfig;

namespace ServiceLib.Tests.CoreConfig;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>The cores' control APIs answer only on loopback and only with SvoRay's secret.</summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayCoreApiTests
{
    [Test]
    public void Secret_ShouldBeLongAndRandomLooking()
    {
        SvoRayCoreApi.Secret.Should().HaveLength(64).And.MatchRegex("^[0-9a-f]+$");
    }

    [Test]
    public void SingboxClashApi_ShouldAskForTheSecretOnLoopback()
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.sing_box);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var context = CoreConfigTestFactory.CreateContext(config,
            CoreConfigTestFactory.CreateVmessNode(ECoreType.sing_box), ECoreType.sing_box);

        var result = new CoreConfigSingboxService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue(result.Msg);
        var api = JsonUtils.Deserialize<SingboxConfig>(result.Data!.ToString())!.experimental!.clash_api!;
        api.secret.Should().NotBeNullOrEmpty().And.Be(SvoRayCoreApi.Secret);
        api.external_controller.Should().StartWith($"{Global.Loopback}:");
    }

    [Test]
    public void XraySwitchApi_ShouldListenOnLoopbackOnly()
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.Xray);
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var first = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray, "a", "a");
        var second = CoreConfigTestFactory.CreateVmessNode(ECoreType.Xray, "b", "b");
        var context = CoreConfigTestFactory.CreateContext(config, first, ECoreType.Xray) with
        {
            SwitchCandidates = [first, second],
        };

        var result = new CoreConfigV2rayService(context).GenerateClientConfigContent();

        result.Success.Should().BeTrue(result.Msg);
        var api = JsonUtils.Deserialize<V2rayConfig>(result.Data!.ToString())!.api;
        api.Should().NotBeNull();
        api!.listen.Should().StartWith($"{Global.Loopback}:");
    }

    [Test]
    public void Authorize_ShouldSendTheSecretOnlyToLoopback()
    {
        using var local = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:9090/version");
        using var remote = new HttpRequestMessage(HttpMethod.Get, "https://example.com/version");

        SvoRayCoreApi.Authorize(local);
        SvoRayCoreApi.Authorize(remote);

        local.Headers.Authorization?.Parameter.Should().Be(SvoRayCoreApi.Secret);
        remote.Headers.Authorization.Should().BeNull();
    }

    [Test]
    [Arguments("GET /pac HTTP/1.1\r\nHost: 127.0.0.1:10810\r\n\r\n", true)]
    [Arguments("GET /pac HTTP/1.1\r\nhost: localhost:10810\r\n\r\n", true)]
    [Arguments("GET /pac HTTP/1.1\r\nHost: [::1]:10810\r\n\r\n", true)]
    [Arguments("GET /pac HTTP/1.0\r\n\r\n", true)]
    [Arguments("GET /pac HTTP/1.1\r\nHost: rebind.example:10810\r\n\r\n", false)]
    [Arguments("GET /pac HTTP/1.1\r\nHost: 192.0.2.1:10810\r\n\r\n", false)]
    [Arguments("GET /pac HTTP/1.1\r\nHost: 127.0.0.1.example\r\n\r\n", false)]
    public void HasLoopbackHost_ShouldRefuseOtherHosts(string request, bool allowed)
    {
        SvoRayCoreApi.HasLoopbackHost(request).Should().Be(allowed);
    }
}
