namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayFileSystemTests
{
    private static string NewFolder()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "svoray-filesystem-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Remove(string folder)
    {
        try
        {
            // .NET does not follow links here either; the tests' own folders only.
            Directory.Delete(folder, true);
        }
        catch (IOException)
        {
        }
    }

    private static void RemoveLink(string link)
    {
        if (Directory.Exists(link))
        {
            Directory.Delete(link); // the junction only, not what it points to
        }
    }

    [Test]
    public void DeleteDirectory_RemovesRealFoldersAndFiles()
    {
        var folder = NewFolder();
        var target = Path.Combine(folder, "temp");
        Directory.CreateDirectory(Path.Combine(target, "a", "b"));
        File.WriteAllText(Path.Combine(target, "one.txt"), "1");
        File.WriteAllText(Path.Combine(target, "a", "b", "two.txt"), "2");
        try
        {
            SvoRayFileSystem.DeleteDirectory(target);

            Directory.Exists(target).Should().BeFalse();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void DeleteDirectory_DoesNothingForAMissingFolder()
    {
        var folder = NewFolder();
        try
        {
            var act = () => SvoRayFileSystem.DeleteDirectory(Path.Combine(folder, "missing"));

            act.Should().NotThrow();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void DeleteDirectory_RemovesAJunctionInsideWithoutTouchingItsTarget()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = NewFolder();
        var outside = NewFolder();
        var target = Path.Combine(folder, "temp");
        var link = Path.Combine(target, "nested", "link");
        Directory.CreateDirectory(Path.Combine(target, "nested"));
        var victim = Path.Combine(outside, "keep.txt");
        File.WriteAllText(victim, "not ours");
        File.WriteAllText(Path.Combine(target, "nested", "ours.txt"), "ours");
        try
        {
            if (!MakeJunction(link, outside))
            {
                return; // cannot create one here; nothing to check
            }

            SvoRayFileSystem.DeleteDirectory(target);

            Directory.Exists(target).Should().BeFalse("the folder and the link in it are gone");
            File.Exists(victim).Should().BeTrue("the folder behind a junction is not entered");
        }
        finally
        {
            RemoveLink(link);
            Remove(folder);
            Remove(outside);
        }
    }

    [Test]
    public void DeleteDirectory_OfAJunctionRemovesOnlyTheLink()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = NewFolder();
        var outside = NewFolder();
        var link = Path.Combine(folder, "temp");
        var victim = Path.Combine(outside, "keep.txt");
        File.WriteAllText(victim, "not ours");
        try
        {
            if (!MakeJunction(link, outside))
            {
                return;
            }
            SvoRayFileSystem.IsReparsePoint(link).Should().BeTrue();

            SvoRayFileSystem.DeleteDirectory(link);

            Directory.Exists(link).Should().BeFalse();
            File.Exists(victim).Should().BeTrue();
        }
        finally
        {
            RemoveLink(link);
            Remove(folder);
            Remove(outside);
        }
    }

    [Test]
    public void DeleteExpiredFiles_CleansARealFolder()
    {
        var folder = NewFolder();
        var old = Path.Combine(folder, "old.txt");
        var fresh = Path.Combine(folder, "fresh.txt");
        File.WriteAllText(old, "old");
        File.WriteAllText(fresh, "fresh");
        File.SetCreationTime(old, DateTime.Now.AddDays(-30));
        try
        {
            FileUtils.DeleteExpiredFiles(folder, DateTime.Now.AddDays(-7));

            File.Exists(old).Should().BeFalse();
            File.Exists(fresh).Should().BeTrue();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void DeleteExpiredFiles_DoesNotCleanThroughAJunction()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = NewFolder();
        var outside = NewFolder();
        var link = Path.Combine(folder, "guiLogs");
        var victim = Path.Combine(outside, "old.txt");
        File.WriteAllText(victim, "not ours");
        File.SetCreationTime(victim, DateTime.Now.AddDays(-30));
        try
        {
            if (!MakeJunction(link, outside))
            {
                return;
            }

            FileUtils.DeleteExpiredFiles(link, DateTime.Now.AddDays(-7));

            File.Exists(victim).Should().BeTrue("a log folder replaced by a link is not cleaned through it");
        }
        finally
        {
            RemoveLink(link);
            Remove(folder);
            Remove(outside);
        }
    }

    [Test]
    public void IsReparsePoint_IsFalseForARealFolder()
    {
        var folder = NewFolder();
        try
        {
            SvoRayFileSystem.IsReparsePoint(folder).Should().BeFalse();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    [Arguments(@"\\server\share\guiTemps")]
    [Arguments(@"\\?\C:\guiTemps")]
    [Arguments("guiTemps")]
    public void APathNotOnALocalDrive_IsNeitherLookedAtNorDeleted(string path)
    {
        SvoRayFileSystem.IsReparsePoint(path).Should().BeTrue("nothing is cleaned through it");
        var act = () => SvoRayFileSystem.DeleteDirectory(path);
        act.Should().NotThrow();
    }

    private static bool MakeJunction(string link, string target)
    {
        try
        {
            var info = new System.Diagnostics.ProcessStartInfo("cmd.exe")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            };
            info.ArgumentList.Add("/c");
            info.ArgumentList.Add("mklink");
            info.ArgumentList.Add("/J");
            info.ArgumentList.Add(link);
            info.ArgumentList.Add(target);
            using var process = System.Diagnostics.Process.Start(info)!;
            process.WaitForExit();
            return process.ExitCode == 0 && Directory.Exists(link);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // no cmd.exe here
        }
    }
}
