using ServiceLib.Common;
using ServiceLib.Manager;
using ServiceLib.Models.CoreConfigs;
using ServiceLib.Services;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The cores run from the program folder (admin-only in an install), never from the copy in the
/// user-writable data folder, and v2rayN's updater does not replace them.
/// </summary>
[NotInParallel(nameof(SvoRayCoreBinTests))]
public class SvoRayCoreBinTests
{
    // No test sets SVORAY_LOCAL_APPLICATION_DATA: it is process-wide, and a test running beside
    // one that did would write into the real %LOCALAPPDATA%\SvoRay. GetCoreBinPath does not read it.

    [Test]
    public void CoreBinPath_ShouldBeTheBinFolderNextToTheExe()
    {
        var program = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin");

        Utils.GetCoreBinPath("").Should().Be(program);
        Utils.GetCoreBinPath("xray.exe", ECoreType.Xray.ToString())
            .Should().Be(Path.Combine(program, "xray", "xray.exe"));
        Utils.GetCoreBinPath("sing-box.exe", ECoreType.sing_box.ToString())
            .Should().Be(Path.Combine(program, "sing_box", "sing-box.exe"));
        Utils.GetCoreBinPath("EnableLoopback.exe").Should().Be(Path.Combine(program, "EnableLoopback.exe"));
    }

    [Test]
    public void CoreBinPath_ShouldBeTheDataBinFolder_InAPortableCopy()
    {
        if (Environment.GetEnvironmentVariable(Global.LocalAppData) == "1")
        {
            return;
        }

        Path.TrimEndingDirectorySeparator(Utils.GetCoreBinPath(""))
            .Should().Be(Path.TrimEndingDirectorySeparator(Path.Combine(Utils.StartupPath(), "bin")));
    }

    [Test]
    public void CoreExecFile_ShouldBeFoundInTheProgramFolder()
    {
        // A core type SvoRay does not ship and an unlikely name, so nothing real is touched.
        var name = "svoray-test-core-" + Guid.NewGuid().ToString("N");
        var folder = Utils.GetCoreBinPath("", ECoreType.juicity.ToString());
        var exe = Path.Combine(folder, Utils.GetExeName(name));
        var info = new CoreInfo { CoreType = ECoreType.juicity, CoreExes = [name] };
        try
        {
            CoreInfoManager.Instance.GetCoreExecFile(info, out var missing).Should().BeEmpty();
            missing.Should().Contain(folder, "the notice names the folder the core is looked for in");

            Directory.CreateDirectory(folder);
            File.WriteAllText(exe, "");

            CoreInfoManager.Instance.GetCoreExecFile(info, out var msg).Should().Be(exe);
            msg.Should().BeEmpty();
        }
        finally
        {
            File.Delete(exe);
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
    }

    [Test]
    [Arguments("xray.exe")]
    [Arguments("sing-box.EXE")]
    [Arguments("wintun.dll")]
    [Arguments("libcronet.dll")]
    [Arguments("EnableLoopback.exe")]
    [Arguments("xray")]
    [Arguments("libcronet.so")]
    [Arguments("libcronet.dylib")]
    public void IsCoreProgramFile_ShouldTakeExecutablesAndLibraries(string name)
    {
        Utils.IsCoreProgramFile(name).Should().BeTrue();
    }

    [Test]
    [Arguments("geosite.dat")]
    [Arguments("geoip.dat")]
    [Arguments("geoip-only-cn-private.dat")]
    [Arguments("Country.mmdb")]
    [Arguments("geoip.metadb")]
    [Arguments("geosite-google.srs")]
    [Arguments("cache.db")]
    public void IsCoreProgramFile_ShouldLeaveTheDataTheCoresRead(string name)
    {
        Utils.IsCoreProgramFile(name).Should().BeFalse();
    }

    [Test]
    public void SeedingTheDataFolder_ShouldCopyGeoFilesAndRuleSetsButNoPrograms()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "svoray-core-bin-tests", Guid.NewGuid().ToString("N"));
        var program = Path.Combine(root, "program", "bin");
        var data = Path.Combine(root, "data", "bin");
        try
        {
            foreach (var file in new[]
            {
                "geosite.dat", "geoip.dat", "EnableLoopback.exe",
                Path.Combine("xray", "xray.exe"), Path.Combine("xray", "wintun.dll"),
                Path.Combine("sing_box", "sing-box.exe"), Path.Combine("sing_box", "libcronet.dll"),
                Path.Combine("srss", "geosite-google.srs"),
            })
            {
                var path = Path.Combine(program, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "new");
            }
            // A geo file the geo update already refreshed in the data folder stays.
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "geosite.dat"), "updated");

            FileUtils.CopyDirectory(program, data, true, false, skipFile: Utils.IsCoreProgramFile);

            Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(data, path))
                .Order(StringComparer.Ordinal)
                .Should().Equal("geoip.dat", "geosite.dat", Path.Combine("srss", "geosite-google.srs"));
            File.ReadAllText(Path.Combine(data, "geosite.dat")).Should().Be("updated");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Test]
    public void Updater_ShouldOfferNoCore()
    {
        CoreInfoManager.Instance.GetCheckUpdateCoreTypes().Should().BeEmpty();
        foreach (var core in new[] { ECoreType.Xray, ECoreType.sing_box, ECoreType.mihomo, ECoreType.v2rayN, ECoreType.v2fly })
        {
            CoreInfoManager.Instance.IsCheckUpdateSupported(core).Should().BeFalse(core.ToString());
        }
    }

    [Test]
    public async Task Updater_ShouldRefuseToCheckOrDownloadACore()
    {
        var messages = new List<string>();
        var service = new UpdateService(new Config(), (_, msg) =>
        {
            messages.Add(msg);
            return Task.CompletedTask;
        });

        var check = await service.CheckHasUpdateOnly(ECoreType.Xray, preRelease: true, blProxy: false);
        check.Success.Should().BeFalse();
        check.Msg.Should().Be(ResUI.MsgNotSupport);

        (await service.CheckHasUpdateOnlyAll(blProxy: false)).Should().BeEmpty();

        await service.CheckUpdateCore(ECoreType.sing_box, preRelease: true, blProxy: false);
        messages.Should().ContainSingle().Which.Should().Contain(ResUI.MsgNotSupport);
    }
}
