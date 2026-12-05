using ServiceLib.Handler;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayDurabilityTests
{
    private const long Now = 1_800_000_000;

    private static string NewFolder()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "svoray-durability-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Remove(string folder)
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (IOException)
        {
        }
    }

    // ---- clock

    [Test]
    [Arguments(Now - 100, 100, true)]
    [Arguments(Now - 99, 100, false)]
    [Arguments(Now + 1, 100, true)] // in the future: expired
    [Arguments(0L, 100, true)]
    public void IsExpired_CountsAFutureStampAsExpired(long stamp, long interval, bool expected)
    {
        SvoRayClock.IsExpired(stamp, Now, interval).Should().Be(expected);
    }

    [Test]
    public void IsSubscriptionDue_ASubscriptionStampedInTheFutureIsDue()
    {
        var sub = new SubItem { Enabled = true, AutoUpdateInterval = 360, UpdateTime = Now + 3600 };

        SvoRayAutoUpdate.IsSubscriptionDue(sub, Now).Should().BeTrue();
    }

    [Test]
    public void ShouldOffer_AnOfferStampedInTheFutureIsOfferedAgain()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(Now);

        SvoRayAppUpdate.ShouldOffer(new Version(0, 6, 5), "0.6.5", Now + 3600, now).Should().BeTrue();
    }

    // ---- settings file

    [Test]
    [Arguments("{ this is not json")]
    [Arguments("")]
    public void Read_RestoresADamagedFileFromTheBackup(string damaged)
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "guiNConfig.json");
            File.WriteAllText(path + ".bak", JsonUtils.Serialize(new Config { SvoRayItem = new() { LastGeoUpdate = 42 } }));
            File.WriteAllText(path, damaged);

            var (config, state, restored) = SvoRayConfigFile.Read(path);

            state.Should().Be(SvoRayConfigFile.EReadState.Ok);
            restored.Should().BeTrue();
            config!.SvoRayItem.LastGeoUpdate.Should().Be(42);
            JsonUtils.Deserialize<Config>(File.ReadAllText(path)).Should().NotBeNull();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Read_RestoresAMissingFileFromTheBackup()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "guiNConfig.json");
            File.WriteAllText(path + ".bak", JsonUtils.Serialize(new Config { SvoRayItem = new() { LastGeoUpdate = 7 } }));

            var (config, _, restored) = SvoRayConfigFile.Read(path);

            restored.Should().BeTrue();
            config!.SvoRayItem.LastGeoUpdate.Should().Be(7);
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Read_ReportsAFirstRunAndAnUnusablePairApart()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "guiNConfig.json");
            SvoRayConfigFile.Read(path).State.Should().Be(SvoRayConfigFile.EReadState.Missing);

            File.WriteAllText(path, "garbage");
            File.WriteAllText(path + ".bak", "garbage too");
            SvoRayConfigFile.Read(path).State.Should().Be(SvoRayConfigFile.EReadState.Failed);
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public async Task SaveConfig_KeepsThePreviousVersionAsTheBackup()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "guiNConfig.json");
            await ConfigHandler.SaveConfigTo(new Config { SvoRayItem = new() { LastGeoUpdate = 1 } }, path);
            await ConfigHandler.SaveConfigTo(new Config { SvoRayItem = new() { LastGeoUpdate = 2 } }, path);

            SvoRayConfigFile.Read(path).Config!.SvoRayItem.LastGeoUpdate.Should().Be(2);
            JsonUtils.Deserialize<Config>(File.ReadAllText(path + ".bak"))!.SvoRayItem.LastGeoUpdate.Should().Be(1);
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public async Task SaveConfig_ParallelSavesNeitherFailNorCorruptTheFile()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "guiNConfig.json");
            var saves = Enumerable.Range(1, 40)
                .Select(i => Task.Run(() => ConfigHandler.SaveConfigTo(new Config { SvoRayItem = new() { LastGeoUpdate = i } }, path)))
                .ToArray();

            var results = await Task.WhenAll(saves);

            results.Should().OnlyContain(r => r == 0);
            var (config, state, restored) = SvoRayConfigFile.Read(path);
            state.Should().Be(SvoRayConfigFile.EReadState.Ok);
            restored.Should().BeFalse();
            config!.SvoRayItem.LastGeoUpdate.Should().BeInRange(1, 40);
            File.Exists(path + "_temp").Should().BeFalse();
        }
        finally
        {
            Remove(folder);
        }
    }

    // ---- installer cleanup

    [Test]
    public void Clean_LeavesOnlyTheCurrentInstallerAndWorksRecursively()
    {
        var folder = NewFolder();
        try
        {
            var nested = Path.Combine(folder, "old");
            Directory.CreateDirectory(nested);
            File.WriteAllText(Path.Combine(folder, "SvoRay-0.6.0-setup.exe"), "a");
            File.WriteAllText(Path.Combine(folder, "SvoRay-0.7.0-setup.exe"), "b");
            File.WriteAllText(Path.Combine(nested, "SvoRay-0.5.0-setup.exe"), "c");
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "keep");

            SvoRayInstallerCleanup.Clean(folder, "SvoRay-0.7.0-setup.exe");

            Directory.EnumerateFiles(folder, "SvoRay-*-setup.exe", SearchOption.AllDirectories)
                .Select(f => Path.GetFileName(f)).Should().Equal("SvoRay-0.7.0-setup.exe");
            File.Exists(Path.Combine(folder, "notes.txt")).Should().BeTrue();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Clean_DoesNotFollowAJunctionOutOfTheFolder()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = NewFolder();
        var outside = NewFolder();
        var link = Path.Combine(folder, "link");
        try
        {
            var victim = Path.Combine(outside, "SvoRay-0.1.0-setup.exe");
            File.WriteAllText(victim, "not ours");
            if (!MakeJunction(link, outside))
            {
                return; // cannot create one here; nothing to check
            }

            SvoRayInstallerCleanup.Clean(folder, "SvoRay-0.7.0-setup.exe");

            File.Exists(victim).Should().BeTrue("the folder behind a junction is not ours to clean");
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link); // the junction only, not what it points to
            }
            Remove(folder);
            Remove(outside);
        }
    }

    private static bool MakeJunction(string link, string target)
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

    // ---- system proxy consistency

    [Test]
    [Arguments(ESysProxyType.ForcedClear, true, "127.0.0.1:10808", 10808, true)]
    [Arguments(ESysProxyType.ForcedClear, true, "http=127.0.0.1:10810;socks=127.0.0.1:10808", 10808, true)]
    [Arguments(ESysProxyType.ForcedClear, true, "localhost:10808", 10808, true)]
    [Arguments(ESysProxyType.ForcedClear, false, "127.0.0.1:10808", 10808, false)] // proxy is off
    [Arguments(ESysProxyType.ForcedClear, true, "corp-proxy:8080", 10808, false)] // someone else's
    [Arguments(ESysProxyType.ForcedClear, true, "127.0.0.1:3128", 10808, false)] // another local program's
    [Arguments(ESysProxyType.ForcedChange, true, "127.0.0.1:10808", 10808, false)] // proxy mode: SvoRay sets it
    [Arguments(ESysProxyType.Pac, true, "127.0.0.1:10808", 10808, false)]
    [Arguments(ESysProxyType.Unchanged, true, "127.0.0.1:10808", 10808, false)]
    [Arguments(ESysProxyType.ForcedClear, true, null, 10808, false)]
    public void ShouldClear_ClearsOnlyAProxyOfOursOutsideProxyMode(ESysProxyType mode, bool enabled, string? server, int port, bool expected)
    {
        SvoRaySysProxyConsistency.ShouldClear(mode, enabled, server, port).Should().Be(expected);
    }

    // ---- database

    [Test]
    public void Prepare_SetsADamagedDatabaseAsideAndLeavesRoomForANewOne()
    {
        var folder = NewFolder();
        try
        {
            var db = Path.Combine(folder, "guiNDB.db");
            File.WriteAllText(db, new string('x', 4096));

            SvoRayDatabaseGuard.Prepare(db, new DateTime(2026, 12, 5));

            File.Exists(db).Should().BeFalse();
            File.Exists(db + ".broken-20261205").Should().BeTrue();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Prepare_KeepsADailyBackupOfAGoodDatabaseAndThreeOfThem()
    {
        var folder = NewFolder();
        try
        {
            var db = Path.Combine(folder, "guiNDB.db");
            using (var connection = new SQLite.SQLiteConnection(db))
            {
                connection.Execute("CREATE TABLE t (a INTEGER)");
                connection.Execute("INSERT INTO t VALUES (1)");
            }

            for (var day = 1; day <= 5; day++)
            {
                SvoRayDatabaseGuard.Prepare(db, new DateTime(2026, 12, day));
            }
            SvoRayDatabaseGuard.Prepare(db, new DateTime(2026, 12, 5)); // same day: nothing new

            File.Exists(db).Should().BeTrue();
            Directory.EnumerateFiles(folder, "guiNDB.db.bak-*").Select(f => Path.GetFileName(f))
                .OrderBy(n => n, StringComparer.Ordinal)
                .Should().Equal("guiNDB.db.bak-20261203", "guiNDB.db.bak-20261204", "guiNDB.db.bak-20261205");
        }
        finally
        {
            Remove(folder);
        }
    }
}
