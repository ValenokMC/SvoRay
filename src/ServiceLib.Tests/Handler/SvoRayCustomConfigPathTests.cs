using ServiceLib.Common;
using ServiceLib.Tests.CoreConfig;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// Paths SvoRay (elevated) takes from data it does not control: a custom server's address, which
/// the database holds and a restored backup brings back, and rule-set names from routing rules,
/// which a subscription sends.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayCustomConfigPathTests
{
    [Test]
    public void OwnConfigFile_ShouldBeTheCopyInTheConfigFolder()
    {
        var name = $"{Guid.NewGuid():N}.json";

        SvoRayPaths.OwnConfigFile(name).Should().Be(Utils.GetConfigPath(name));
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(@"C:\Windows\System32\drivers\etc\hosts")]
    [Arguments("C:/Windows/win.ini")]
    [Arguments(@"..\guiNConfig.json")]
    [Arguments("../guiNConfig.json")]
    [Arguments(@"\\svoray-test.invalid\share\config.json")]
    [Arguments(@"\\?\C:\Windows\win.ini")]
    [Arguments("C:win.ini")]
    public void OwnConfigFile_ShouldRefuseAnAddressThatLeavesTheConfigFolder(string? address)
    {
        SvoRayPaths.OwnConfigFile(address).Should().BeNull();
    }

    [Test]
    [Arguments("a.json")]
    [Arguments("a.JSON")]
    [Arguments("a.yaml")]
    [Arguments("a.yml")]
    [Arguments("a.txt")]
    public void OpenConfigFileCommand_ShouldHandAConfigFileToItsProgram(string name)
    {
        var file = Utils.GetConfigPath(name);

        SvoRayPaths.OpenConfigFileCommand(file).Should().Be((file, string.Empty));
    }

    [Test]
    [Arguments("a.exe")]
    [Arguments("a.bat")]
    [Arguments("a.cmd")]
    [Arguments("a.lnk")]
    [Arguments("a.ps1")]
    [Arguments("a.json.exe")]
    [Arguments("a")]
    public void OpenConfigFileCommand_ShouldOpenAnythingElseInNotepad(string name)
    {
        var file = Utils.GetConfigPath(name);

        var (fileName, arguments) = SvoRayPaths.OpenConfigFileCommand(file);

        fileName.Should().Be(Path.Combine(Environment.SystemDirectory, "notepad.exe"));
        arguments.Should().Be(file);
    }

    [Test]
    [Arguments(@"\\svoray-test.invalid\share\config.yaml")]
    [Arguments(@"\\?\UNC\svoray-test.invalid\share\config.yaml")]
    [Arguments("")]
    [Arguments(null)]
    public void ResolveCustomServerFile_ShouldRefuseWhatIsNotALocalFile(string? address)
    {
        SvoRayPaths.ResolveCustomServerFile(address).Should().BeNull();
    }

    [Test]
    public async Task GenerateClientConfigContent_ShouldNotUseARuleSetFileOutsideTheSrssFolder()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var config = CoreConfigTestFactory.CreateConfig();
        CoreConfigTestFactory.BindAppManagerConfig(config);

        // A file next to the srss folder that a rule-set name with ".." would reach.
        var name = $"svoray-escape-{Guid.NewGuid():N}";
        var outside = Path.GetFullPath(Path.Combine(Utils.GetBinPath("srss"), "..", $"{name}.srs"));
        await File.WriteAllBytesAsync(outside, [0]);
        try
        {
            var geosite = $@"x\..\..\{name}";
            var node = CoreConfigTestFactory.CreateSocksNode(ECoreType.sing_box, "n-escape", "escape");
            var context = CoreConfigTestFactory.CreateContext(config, node, ECoreType.sing_box) with
            {
                RoutingItem = new RoutingItem
                {
                    Id = "r-escape",
                    Remarks = "escape",
                    RuleSet = JsonUtils.Serialize(new List<RulesItem>
                    {
                        new()
                        {
                            Enabled = true,
                            RuleType = ERuleType.Routing,
                            OutboundTag = Global.DirectTag,
                            Domain = [$"geosite:{geosite}"],
                        },
                    }),
                    DomainStrategy = Global.AsIs,
                    DomainStrategy4Singbox = string.Empty,
                },
            };

            var result = new CoreConfigSingboxService(context).GenerateClientConfigContent();

            result.Success.Should().BeTrue($"ret msg: {result.Msg}");
            var cfg = JsonUtils.Deserialize<SingboxConfig>(result.Data!.ToString())!;
            var ruleSet = cfg.route.rule_set?.SingleOrDefault(r => r.tag == $"geosite-{geosite}");
            ruleSet.Should().NotBeNull();
            ruleSet!.type.Should().Be("remote");
            ruleSet.path.Should().BeNull();
        }
        finally
        {
            File.Delete(outside);
        }
    }
}
