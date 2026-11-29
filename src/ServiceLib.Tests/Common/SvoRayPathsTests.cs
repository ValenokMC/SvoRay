using ServiceLib.Common;
using ServiceLib.Handler;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

[NotInParallel(nameof(SvoRayPathsTests))]
public class SvoRayPathsTests
{
    [Test]
    public void IsLocalPath_ShouldAcceptFullyQualifiedPathsOnTheSystemDrive()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var system = Path.GetPathRoot(Environment.SystemDirectory)!;

        SvoRayPaths.IsLocalPath(system).Should().BeTrue();
        SvoRayPaths.IsLocalPath(Path.Combine(system, "Games", "Steam")).Should().BeTrue();
        SvoRayPaths.IsLocalPath(system.Replace('\\', '/') + "Games/Steam").Should().BeTrue();
        SvoRayPaths.IsLocalPath(Path.GetTempPath()).Should().BeTrue();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("Games")]
    [Arguments(@"..\Games")]
    [Arguments("C:Games")]
    [Arguments(@"\Games")]
    [Arguments(@"\\attacker\share\Games")]
    [Arguments("//attacker/share/Games")]
    [Arguments(@"\\?\C:\Games")]
    [Arguments(@"\\.\PhysicalDrive0")]
    [Arguments(@"\\?\UNC\attacker\share")]
    [Arguments("C:\\Games\u0000evil")]
    public void IsLocalPath_ShouldRefuseSharesDevicesAndRelativePaths(string? path)
    {
        SvoRayPaths.IsLocalPath(path).Should().BeFalse();
    }

    [Test]
    public void ExactCase_ShouldNotTouchAShareFromALauncherRecord()
    {
        SvoRayGames.ExactCase(@"\\attacker\share\Games").Should().BeNull();
        SvoRayGames.BuildFolderEntries([@"\\attacker\share\Games"]).Should().BeEmpty();
    }

    [Test]
    [Arguments("google")]
    [Arguments("geolocation-!cn")]
    [Arguments("category-ads-all")]
    [Arguments("google@cn")]
    public void IsPlainFileName_ShouldAcceptRuleSetNames(string name)
    {
        SvoRayPaths.IsPlainFileName(name).Should().BeTrue();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("..")]
    [Arguments(@"google@..\..\..\evil")]
    [Arguments("google@../../evil")]
    [Arguments(@"a\b")]
    [Arguments("a/b")]
    [Arguments("C:evil")]
    [Arguments("evil\u0000")]
    public void IsPlainFileName_ShouldRefuseNamesThatLeaveTheFolder(string? name)
    {
        SvoRayPaths.IsPlainFileName(name).Should().BeFalse();
    }

    [Test]
    public void FontFiles_ShouldListOnlyTheFontFilesDirectlyInTheFolder()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var own = TestFolder("svoray-fonts-");
        var fonts = Path.Combine(own, "guiFonts");
        Directory.CreateDirectory(Path.Combine(fonts, "nested"));
        try
        {
            foreach (var name in new[] { "b.TTC", "a.ttf", "notes.txt", "c.ttfx", Path.Combine("nested", "d.ttf") })
            {
                File.WriteAllText(Path.Combine(fonts, name), "");
            }

            var files = SvoRayPaths.FontFiles(fonts, own);

            files.Select(Path.GetFileName).Should().Equal("a.ttf", "b.TTC");
            files.Should().OnlyContain(file => Path.GetDirectoryName(file) == fonts);
        }
        finally
        {
            Directory.Delete(own, recursive: true);
        }
    }

    [Test]
    public void FontFiles_ShouldReadNothingOutsideSvoRaysFolderOrOffTheLocalDrives()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var own = TestFolder("svoray-own-");
        var elsewhere = TestFolder("svoray-elsewhere-");
        Directory.CreateDirectory(own);
        Directory.CreateDirectory(elsewhere);
        try
        {
            File.WriteAllText(Path.Combine(elsewhere, "a.ttf"), "");

            SvoRayPaths.FontFiles(elsewhere, own).Should().BeEmpty();
            SvoRayPaths.FontFiles(Path.Combine(own, "..", Path.GetFileName(elsewhere)), own).Should().BeEmpty();
            SvoRayPaths.FontFiles(@"\\host\share\guiFonts", own).Should().BeEmpty();
            SvoRayPaths.FontFiles(Path.Combine(own, "missing"), own).Should().BeEmpty();
            SvoRayPaths.FontFiles(null, own).Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(own, recursive: true);
            Directory.Delete(elsewhere, recursive: true);
        }
    }

    /// <summary>
    /// A fresh folder next to the test assembly, never under one an environment variable names
    /// (TEMP), which CodeQL rightly reads as a path from outside.
    /// </summary>
    private static string TestFolder(string prefix)
        => Path.Combine(AppContext.BaseDirectory, "svoray-paths-tests", prefix + Guid.NewGuid().ToString("N"));
}
