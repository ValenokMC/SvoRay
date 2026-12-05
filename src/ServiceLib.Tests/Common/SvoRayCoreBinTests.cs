using ServiceLib.Common;
using ServiceLib.Handler;
using ServiceLib.Manager;
using ServiceLib.Models.CoreConfigs;
using ServiceLib.Services;
using ServiceLib.ViewModels;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The cores run from the program folder, only while no one but an administrator can change it,
/// never from the copy in the user-writable data folder; v2rayN's updater does not replace them.
/// </summary>
[NotInParallel(nameof(SvoRayCoreGuard))]
public class SvoRayCoreBinTests
{
    // No test sets SVORAY_LOCAL_APPLICATION_DATA: it is process-wide, and a test running beside
    // one that did would write into the real %LOCALAPPDATA%\SvoRay. GetCoreBinPath does not read it.

    private static readonly Func<string, string?> RealGuard = SvoRayCoreGuard.FindProblem;

    [After(Test)]
    public void RestoreGuard() => SvoRayCoreGuard.FindProblem = RealGuard;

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
    public void Guard_ShouldRefuseACoreInAFolderTheUserCanWrite()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        // What a ZIP unpacked into Downloads looks like: the user owns and can change everything.
        var root = TestFolder();
        var exe = Path.Combine(root, "bin", "xray", "xray.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllText(exe, "");
        try
        {
            SvoRayCoreGuard.FindWritable(exe, root).Should().NotBeNull();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public void Guard_ShouldAcceptAProgramOnlyAdministratorsCanChange()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        // System32 belongs to TrustedInstaller; users may only read and run what is in it.
        var system = Environment.SystemDirectory;

        SvoRayCoreGuard.FindWritable(Path.Combine(system, "cmd.exe"), system).Should().BeNull();
    }

    [Test]
    public void Guard_ShouldRefuseAProgramOutsideTheProgramFolderOrMissing()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var system = Environment.SystemDirectory;
        var cmd = Path.Combine(system, "cmd.exe");

        SvoRayCoreGuard.FindWritable(cmd, Path.Combine(system, "drivers")).Should().Be(cmd);
        SvoRayCoreGuard.FindWritable(Path.Combine(system, "drivers", "..", "cmd.exe"), Path.Combine(system, "drivers"))
            .Should().Be(cmd, "a path that climbs out of the folder is not in it");
        var missing = Path.Combine(system, "svoray-missing-" + Guid.NewGuid().ToString("N") + ".exe");
        SvoRayCoreGuard.FindWritable(missing, system).Should().Be(missing);
    }

    [Test]
    public void CoreExecFile_ShouldBeFoundInTheProgramFolder_OnlyWhileTheGuardAllowsIt()
    {
        // A core type SvoRay does not ship and an unlikely name, so nothing real is touched.
        var name = "svoray-test-core-" + Guid.NewGuid().ToString("N");
        var folder = Utils.GetCoreBinPath("", ECoreType.juicity.ToString());
        var exe = Path.Combine(folder, Utils.GetExeName(name));
        var info = new CoreInfo { CoreType = ECoreType.juicity, CoreExes = [name] };
        try
        {
            CoreInfoManager.Instance.GetCoreExecFile(info, out var missing, out var refusedMissing).Should().BeEmpty();
            missing.Should().Contain(folder, "the notice names the folder the core is looked for in");
            refusedMissing.Should().BeFalse();

            Directory.CreateDirectory(folder);
            File.WriteAllText(exe, "");

            SvoRayCoreGuard.FindProblem = _ => null;
            CoreInfoManager.Instance.GetCoreExecFile(info, out var msg, out var refused).Should().Be(exe);
            msg.Should().BeEmpty();
            refused.Should().BeFalse();

            SvoRayCoreGuard.FindProblem = path => Path.GetDirectoryName(path);
            CoreInfoManager.Instance.GetCoreExecFile(info, out var warning, out refused).Should().BeEmpty();
            refused.Should().BeTrue();
            warning.Should().Be(SvoRayCoreGuard.RefusedMessage(exe, folder));
            warning.Should().Contain(folder).And.Contain(Path.GetFileName(exe));
        }
        finally
        {
            File.Delete(exe);
            DeleteIfEmpty(folder);
        }
    }

    [Test]
    public void KillSwitch_ShouldTrustSvoRayItself_OnlyWhenTheGuardAcceptsIt()
    {
        // A ZIP copy in Downloads could be swapped; the swap must not get past the kill switch.
        var exe = Utils.GetExePath();
        Skip.Unless(File.Exists(exe), "The test host has no file of its own.");

        SvoRayCoreGuard.FindProblem = _ => null;
        SvoRayKillSwitch.DefaultTrustedApps().Should().Contain(exe);

        SvoRayCoreGuard.FindProblem = path => path == exe ? Path.GetDirectoryName(path) : null;
        SvoRayKillSwitch.DefaultTrustedApps().Should().NotContain(exe);
    }

    [Test]
    public void AutoStart_ShouldRefuseAProgramTheGuardRefuses()
    {
        // The logon task runs SvoRay as administrator without asking.
        const string exe = @"C:\Users\Someone\Downloads\SvoRay\SvoRay.exe";

        SvoRayCoreGuard.FindProblem = _ => null;
        AutoStartupHandler.SvoRayAutoStartRefusal(exe).Should().BeNull();

        SvoRayCoreGuard.FindProblem = path => Path.GetDirectoryName(path);
        AutoStartupHandler.SvoRayAutoStartRefusal(exe)
            .Should().Be(string.Format(ResUI.SvoRayAutoStartUnprotected, @"C:\Users\Someone\Downloads\SvoRay"));
    }
    [Test]
    public void KillSwitch_ShouldTrustTheProgramFolderCores_TheGuardAccepts()
    {
        var name = "svoray-test-core-" + Guid.NewGuid().ToString("N") + ".exe";
        var folder = Utils.GetCoreBinPath("", ECoreType.juicity.ToString());
        var exe = Path.Combine(folder, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(exe, "");
        try
        {
            SvoRayCoreGuard.FindProblem = _ => null;
            SvoRayKillSwitch.DefaultTrustedApps().Should().Contain(exe);

            SvoRayCoreGuard.FindProblem = path => path == exe ? folder : null;
            SvoRayKillSwitch.DefaultTrustedApps().Should().NotContain(exe);
        }
        finally
        {
            File.Delete(exe);
            DeleteIfEmpty(folder);
        }
    }

    [Test]
    [Arguments("geosite.dat")]
    [Arguments("geoip.DAT")]
    [Arguments("geoip-only-cn-private.dat")]
    [Arguments("Country.mmdb")]
    [Arguments("geoip.metadb")]
    [Arguments("geosite-google.srs")]
    public void SeededDataFile_ShouldTakeTheGeoFilesAndRuleSetsTheBinShips(string name)
    {
        CoreManager.IsSeededDataFile(name).Should().BeTrue();
    }

    [Test]
    [Arguments("xray.exe")]
    [Arguments("wintun.dll")]
    [Arguments("libcronet.so")]
    [Arguments("xray")]
    [Arguments("EnableLoopback.exe")]
    [Arguments("run.cmd")]
    [Arguments("cache.db")]
    [Arguments("config.json")]
    public void SeededDataFile_ShouldLeaveEverythingElse(string name)
    {
        CoreManager.IsSeededDataFile(name).Should().BeFalse();
    }

    [Test]
    public void SeedDataBin_ShouldCopyMissingGeoFilesAndRuleSetsButNoPrograms()
    {
        var root = TestFolder();
        var program = Path.Combine(root, "program", "bin");
        var data = Path.Combine(root, "data", "bin");
        try
        {
            foreach (var file in new[]
            {
                "geosite.dat", "geoip.dat", "Country.mmdb", "EnableLoopback.exe",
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

            CoreManager.SeedDataBin(program, data).Should().Be(3);

            Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(data, path))
                .Order(StringComparer.Ordinal)
                .Should().Equal("Country.mmdb", "geoip.dat", "geosite.dat", Path.Combine("srss", "geosite-google.srs"));
            File.ReadAllText(Path.Combine(data, "geosite.dat")).Should().Be("updated");
            Directory.Exists(Path.Combine(data, "xray")).Should().BeFalse("no folder is made for the cores");
            Directory.Exists(Path.Combine(data, "sing_box")).Should().BeFalse();

            CoreManager.SeedDataBin(program, data).Should().Be(0, "a second start finds everything there");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public void SeedDataBin_ShouldDoNothing_ForTheSameFolderOrAMissingProgramBin()
    {
        var root = TestFolder();
        var bin = Path.Combine(root, "bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "geosite.dat"), "");
        try
        {
            CoreManager.SeedDataBin(bin, bin + Path.DirectorySeparatorChar).Should().Be(0);
            CoreManager.SeedDataBin(bin, bin.ToUpperInvariant()).Should().Be(0);
            CoreManager.SeedDataBin(Path.Combine(root, "missing"), Path.Combine(root, "data")).Should().Be(0);
            Directory.Exists(Path.Combine(root, "data")).Should().BeFalse();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public void Updater_ShouldOfferNoCore()
    {
        CoreInfoManager.Instance.GetCheckUpdateCoreTypes().Should().BeEmpty();
        foreach (var core in new[] { ECoreType.Xray, ECoreType.sing_box, ECoreType.mihomo, ECoreType.v2rayN, ECoreType.v2fly })
        {
            CoreInfoManager.Instance.IsCheckUpdateSupported(core).Should().BeFalse(core.ToString());
            CheckUpdateViewModel.MayUnpackCore(new CheckUpdateModel { CoreType = core, FileName = "core.zip" })
                .Should().BeFalse(core.ToString());
        }
        CheckUpdateViewModel.MayUnpackCore(new CheckUpdateModel { IsGeoFile = true }).Should().BeFalse();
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

    [Test]
    public async Task DailyCoreCheck_ShouldStopBeforeReadingTheConfig()
    {
        // TaskManager has no config here: the check would throw if it went past its first line.
        await TaskManager.Instance.UpdateTaskRunCheckUpdate();
    }

    /// <summary>
    /// A fresh folder next to the test assembly, never under one an environment variable names
    /// (TEMP), which CodeQL rightly reads as a path from outside.
    /// </summary>
    private static string TestFolder()
        => Path.Combine(AppContext.BaseDirectory, "svoray-core-bin-tests", Guid.NewGuid().ToString("N"));

    private static void DeleteIfEmpty(string folder)
    {
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }
}
