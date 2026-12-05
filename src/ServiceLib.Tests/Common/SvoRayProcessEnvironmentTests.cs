using System.Collections;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayProcessEnvironmentTests
{
    [Test]
    [Arguments("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER", true)]
    [Arguments("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", true)]
    [Arguments("WEBVIEW2_USER_DATA_FOLDER", true)]
    [Arguments("WEBVIEW2_RELEASE_CHANNEL_PREFERENCE", true)]
    [Arguments("webview2_additional_browser_arguments", true)]
    [Arguments("DOTNET_STARTUP_HOOKS", true)]
    [Arguments("dotnet_startup_hooks", true)]
    [Arguments("PATH", false)]
    [Arguments("DOTNET_ROOT", false)]
    [Arguments("XRAY_LOCATION_ASSET", false)]
    [Arguments("WEBVIEW", false)]
    [Arguments("MY_WEBVIEW2_SETTING", false)]
    public void IsUnsafe_CoversWebView2AndStartupHooksOnly(string name, bool expected)
    {
        SvoRayProcessEnvironment.IsUnsafe(name).Should().Be(expected);
    }

    [Test]
    public void Scrub_RemovesTheUnsafeVariablesAndKeepsTheOthers()
    {
        var info = new ProcessStartInfo("core.exe") { UseShellExecute = false };
        info.Environment["WEBVIEW2_BROWSER_EXECUTABLE_FOLDER"] = "x";
        info.Environment["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS"] = "--x";
        info.Environment["WEBVIEW2_USER_DATA_FOLDER"] = "x";
        info.Environment["WEBVIEW2_RELEASE_CHANNEL_PREFERENCE"] = "1";
        info.Environment["DOTNET_STARTUP_HOOKS"] = "x.dll";
        info.Environment["XRAY_LOCATION_ASSET"] = "assets";
        info.Environment["SVORAY_TEST_KEEP"] = "kept";

        SvoRayProcessEnvironment.Scrub(info);

        info.Environment.Keys.Should().NotContain(name => SvoRayProcessEnvironment.IsUnsafe(name));
        info.Environment["XRAY_LOCATION_ASSET"].Should().Be("assets");
        info.Environment["SVORAY_TEST_KEEP"].Should().Be("kept");
    }

    [Test]
    public void UnsafeNames_ListsOnlyTheUnsafeNames()
    {
        var environment = new Hashtable
        {
            ["WEBVIEW2_USER_DATA_FOLDER"] = "x",
            ["DOTNET_STARTUP_HOOKS"] = "x.dll",
            ["PATH"] = "p",
            ["TEMP"] = "t",
        };

        SvoRayProcessEnvironment.UnsafeNames(environment).Should()
            .BeEquivalentTo(["WEBVIEW2_USER_DATA_FOLDER", "DOTNET_STARTUP_HOOKS"]);
    }

    [Test]
    public void FreeTurnEnvironment_LeavesOutTheUnsafeVariables()
    {
        var current = new Hashtable
        {
            ["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS"] = "--x",
            ["DOTNET_STARTUP_HOOKS"] = "x.dll",
            ["TEMP"] = "t",
            ["PATH"] = "elsewhere",
        };

        var environment = SvoRayFreeTurnClient.BuildEnvironment(current, "client-folder");

        environment.Keys.Should().BeEquivalentTo(["TEMP", "PATH"]);
        environment["PATH"].Should().Be("client-folder");
    }

    [Test]
    public void CaptchaProfile_IsSvoRaysOwnFolderInLocalAppData()
    {
        var localAppData = Path.Combine(AppContext.BaseDirectory, "svoray-env-tests", "Local");

        SvoRayCaptchaView.UserDataFolder(localAppData).Should()
            .Be(Path.Combine(localAppData, Global.AppName, "WebView2"));
    }

    [Test]
    public void App_ScrubsItsOwnEnvironmentAtStartup()
    {
        var source = File.ReadAllText(FindRepoFile("src", "v2rayN", "App.xaml.cs"));

        source.Should().Contain("SvoRayProcessEnvironment.ScrubCurrentProcess()");
    }

    [Test]
    public void App_LoadsNoStartupHooksInRelease()
    {
        var project = System.Xml.Linq.XDocument.Load(FindRepoFile("src", "v2rayN", "v2rayN.csproj"));

        project.Descendants("StartupHookSupport").Select(e => e.Value.Trim()).Should().Equal("false");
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
