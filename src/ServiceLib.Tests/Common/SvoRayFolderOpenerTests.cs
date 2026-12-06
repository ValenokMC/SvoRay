using ServiceLib.Common;
using ServiceLib.Handler;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

[NotInParallel(nameof(SvoRayFolderOpenerTests))]
public class SvoRayFolderOpenerTests
{
    [Test]
    public void Normalize_ShouldAcceptAnExistingLocalFolder_SpelledAsOnDisk()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var root = TestFolder();
        try
        {
            var game = Directory.CreateDirectory(Path.Combine(root, "SteamLibrary", "steamapps", "Common")).FullName;

            SvoRayFolderOpener.Normalize(game).Should().Be(game);
            SvoRayFolderOpener.Normalize(game + @"\").Should().Be(game);
            SvoRayFolderOpener.Normalize(game.Replace('\\', '/')).Should().Be(game);
            // Steam keeps library paths lower-cased; Explorer gets the real spelling.
            SvoRayFolderOpener.Normalize(game.ToLowerInvariant()).Should().Be(game);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("Games")]
    [Arguments(@"Games\Some Game")]
    [Arguments(@"..\Games")]
    [Arguments(@"\Games")]
    [Arguments("C:Games")]
    [Arguments(@"\\attacker\share\Games")]
    [Arguments("//attacker/share/Games")]
    [Arguments(@"\\?\C:\Windows")]
    [Arguments(@"\\?\UNC\attacker\share")]
    [Arguments(@"\\.\PhysicalDrive0")]
    [Arguments(@"\\.\C:\Windows")]
    [Arguments(@"C:\")]
    [Arguments("C:/")]
    [Arguments(@"C:\Windows\..\Windows")]
    [Arguments(@"C:\.\Windows")]
    [Arguments(@"C:\\Windows")]
    [Arguments(@"C:\Windows.")]
    [Arguments(@"C:\Windows ")]
    [Arguments("C:\\Windows\"")]
    [Arguments("\"C:\\Windows\"")]
    [Arguments(@"C:\Windows\System32\*")]
    [Arguments(@"C:\Windows\System3?")]
    [Arguments(@"C:\Windows|calc")]
    [Arguments(@"C:\Windows:stream")]
    [Arguments("C:\\Windows\nC:\\Users")]
    [Arguments("C:\\Windows\u0000")]
    [Arguments(@"C:\Windows\notepad.exe")]
    [Arguments("https://example.com/")]
    [Arguments("shell:startup")]
    public void Normalize_ShouldRefuseAnythingButAPlainLocalFolder(string? folder)
    {
        SvoRayFolderOpener.Normalize(folder).Should().BeNull();
        SvoRayFolderOpener.BuildStartInfo(folder).Should().BeNull();
    }

    [Test]
    public void Normalize_ShouldRefuseAFolderThatIsGone()
    {
        var root = TestFolder();
        var game = Directory.CreateDirectory(Path.Combine(root, "Some Game")).FullName;
        SvoRayFolderOpener.Normalize(game).Should().NotBeNull();

        Directory.Delete(root, recursive: true);

        SvoRayFolderOpener.Normalize(game).Should().BeNull();
        SvoRayFolderOpener.Open(game).Should().Be(ESvoRayFolderOpen.NotFound);
    }

    [Test]
    public void Normalize_ShouldRefuseAnOverlongPath()
    {
        SvoRayFolderOpener.Normalize(@"C:\" + new string('a', SvoRayFolderOpener.MaxLength)).Should().BeNull();
    }

    [Test]
    public void BuildStartInfo_ShouldStartExplorerWithTheFolderInQuotes_WithoutTheShell()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var root = TestFolder();
        try
        {
            // A comma outside quotes ends Explorer's path; a space makes no difference.
            var game = Directory.CreateDirectory(Path.Combine(root, "Warhammer 40,000")).FullName;

            var info = SvoRayFolderOpener.BuildStartInfo(game);

            info.Should().NotBeNull();
            info!.FileName.Should().Be(SvoRayUrlOpener.ExplorerPath);
            info.UseShellExecute.Should().BeFalse();
            info.Arguments.Should().Be($"\"{game}\"");
            info.ArgumentList.Should().BeEmpty();
            info.Verb.Should().BeEmpty();
            info.Environment.Keys.Should().NotContain(name => SvoRayProcessEnvironment.IsUnsafe(name));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A fresh folder next to the test assembly, never under one an environment variable names
    /// (TEMP), which CodeQL rightly reads as a path from outside.
    /// </summary>
    private static string TestFolder()
        => Path.Combine(AppContext.BaseDirectory, "svoray-folder-opener-tests", Guid.NewGuid().ToString("N"));
}
