using ServiceLib.Handler;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

[NotInParallel(nameof(SvoRayGamesTests))]
public class SvoRayGamesTests
{
    [Test]
    public void ParseLibraryFolders_ShouldReadEveryLibraryPath()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"c:\\program files (x86)\\steam"
                    "label"		""
                    "apps" { "730" "36451749184" }
                }
                "1"
                {
                    "path"		"F:\\SteamLibrary"
                }
            }
            """;

        SvoRayGames.ParseLibraryFolders(vdf).Should()
            .Equal(@"c:\program files (x86)\steam", @"F:\SteamLibrary");
        SvoRayGames.ParseLibraryFolders(null).Should().BeEmpty();
    }

    /// <summary>
    /// Xray compares folders case-sensitively against the path Windows reports, while Steam keeps
    /// library paths lower-cased. The entry has to come from the directory names on disk.
    /// </summary>
    [Test]
    public void ExactCase_ShouldSpellThePathAsTheFileSystemDoes()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(root.FullName, "SteamLibrary", "steamapps", "Common"));
            var typed = Path.Combine(root.FullName, "steamlibrary", "STEAMAPPS", "common");

            var exact = SvoRayGames.ExactCase(typed);

            exact.Should().NotBeNull();
            exact!.EndsWith(Path.Combine("SteamLibrary", "steamapps", "Common"), StringComparison.Ordinal)
                .Should().BeTrue($"got {exact}");
            Directory.Exists(exact).Should().BeTrue();
            real.Exists.Should().BeTrue();
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Test]
    public void ExactCase_ShouldReturnNullForAMissingFolder()
    {
        SvoRayGames.ExactCase(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).Should().BeNull();
        SvoRayGames.ExactCase(null).Should().BeNull();
    }

    [Test]
    public void BuildFolderEntries_ShouldKeepExistingFoldersOnceAndDropNestedOnes()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var steam = Directory.CreateDirectory(Path.Combine(root.FullName, "Steam")).FullName;
            var common = Directory.CreateDirectory(Path.Combine(steam, "steamapps", "common")).FullName;
            var other = Directory.CreateDirectory(Path.Combine(root.FullName, "Games")).FullName;

            var entries = SvoRayGames.BuildFolderEntries(
                [common, steam, steam.ToUpperInvariant(), other, Path.Combine(root.FullName, "Missing")]);

            entries.Should().HaveCount(2);
            entries.Should().OnlyContain(e => e.EndsWith('/') && !e.Contains('\\'));
            entries.Should().Contain(e => e.EndsWith("/Steam/", StringComparison.Ordinal));
            entries.Should().Contain(e => e.EndsWith("/Games/", StringComparison.Ordinal));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Test]
    public void BuildFolders_ShouldKeepTheFirstSourceAndTheOuterFolder()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var steam = Directory.CreateDirectory(Path.Combine(root.FullName, "Steam")).FullName;
            var common = Directory.CreateDirectory(Path.Combine(steam, "steamapps", "common")).FullName;
            var game = Directory.CreateDirectory(Path.Combine(root.FullName, "Library", "Some Game")).FullName;

            var folders = SvoRayGames.BuildFolders(
            [
                new SvoRayGameCandidate(common, "Steam", ESvoRayGameFolderKind.Library),
                new SvoRayGameCandidate(steam, "Steam", ESvoRayGameFolderKind.Launcher),
                new SvoRayGameCandidate(game, "Epic Games"),
                // The user's own copy of a folder a launcher reported too: the launcher's name stays.
                new SvoRayGameCandidate(game.ToUpperInvariant(), "", ESvoRayGameFolderKind.Custom),
            ]);

            folders.Should().HaveCount(2);
            var launcher = folders.Single(f => f.Entry.EndsWith("/Steam/", StringComparison.Ordinal));
            launcher.Kind.Should().Be(ESvoRayGameFolderKind.Launcher);
            launcher.Path.Should().Be(SvoRayGames.ExactCase(steam));
            var found = folders.Single(f => f.Entry.EndsWith("/Some Game/", StringComparison.Ordinal));
            found.Source.Should().Be("Epic Games");
            found.IsCustom.Should().BeFalse();
            // The same entries as the routing gets from the plain list.
            folders.Select(f => f.Entry).Should().Equal(SvoRayGames.BuildFolderEntries([common, steam, game, game.ToUpperInvariant()]));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Test]
    public void GameFolder_ShouldBeNamedAfterTheGameOrTheLauncher()
    {
        var game = new SvoRayGameFolder("E:/Games/Some Game/", @"E:\Games\Some Game", "Epic Games", ESvoRayGameFolderKind.Game);
        game.Name.Should().Be("Some Game");
        game.Detail.Should().Be("Epic Games");

        var library = new SvoRayGameFolder("E:/SteamLibrary/steamapps/common/", @"E:\SteamLibrary\steamapps\common", "Steam", ESvoRayGameFolderKind.Library);
        library.Name.Should().Be(string.Format(ResUI.SvoRayGameLibraryName, "Steam"));
        library.Detail.Should().Be(ResUI.SvoRayGameKindLibrary);

        var launcher = new SvoRayGameFolder("E:/Steam/", @"E:\Steam", "Steam", ESvoRayGameFolderKind.Launcher);
        launcher.Name.Should().Be("Steam");
        launcher.Detail.Should().Be(ResUI.SvoRayGameKindLauncher);

        var antiCheat = new SvoRayGameFolder("E:/AC/BattlEye/", @"E:\AC\BattlEye", "BattlEye", ESvoRayGameFolderKind.AntiCheat);
        antiCheat.Name.Should().Be("BattlEye");
        antiCheat.Detail.Should().Be(ResUI.SvoRayGameKindAntiCheat);

        // A name the source gave wins, and a detail that only repeats it is left out.
        var roblox = new SvoRayGameFolder("E:/Roblox/Versions/", @"E:\Roblox\Versions", "Roblox", ESvoRayGameFolderKind.Game, "Roblox");
        roblox.Name.Should().Be("Roblox");
        roblox.Detail.Should().BeEmpty();

        var custom = new SvoRayGameFolder("E:/Mine/Old Game/", @"E:\Mine\Old Game", "", ESvoRayGameFolderKind.Custom);
        custom.Name.Should().Be("Old Game");
        custom.Detail.Should().BeEmpty();
    }

    [Test]
    public void FoundAutomatically_ShouldLeaveOutTheUsersFoldersAndSortByName()
    {
        SvoRayGameFolder Game(string name, ESvoRayGameFolderKind kind = ESvoRayGameFolderKind.Game) =>
            new($"E:/Games/{name}/", $@"E:\Games\{name}", "GOG", kind);

        var found = SvoRayGames.FoundAutomatically(
            [Game("zeta"), Game("Mine", ESvoRayGameFolderKind.Custom), Game("Alpha"), Game("beta")]);

        found.Select(f => f.Name).Should().Equal("Alpha", "beta", "zeta");
    }

    [Test]
    public void FindGameFolders_ShouldGiveTheRoutingWhatTheDetailsList()
    {
        // The Routing page shows FindGameFolderDetails, the rule is built from FindGameFolders:
        // the two must never disagree. Runs on whatever this machine has installed.
        var custom = Directory.CreateTempSubdirectory("svoray-mine-");
        try
        {
            var details = SvoRayGames.FindGameFolderDetails([custom.FullName]);

            SvoRayGames.FindGameFolders([custom.FullName]).Should().Equal(details.Select(f => f.Entry));
            if (OperatingSystem.IsWindows())
            {
                details.Should().Contain(f => f.IsCustom && f.Path == SvoRayGames.ExactCase(custom.FullName));
            }
        }
        finally
        {
            custom.Delete(true);
        }
    }

    [Test]
    public void ProcessNames_ShouldCoverTheMainLaunchers()
    {
        SvoRayGames.ProcessNames.Should().Contain(["steam.exe", "steamwebhelper.exe", "EpicGamesLauncher.exe"]);
        SvoRayGames.ProcessNames.Should().NotContain(n => n.Contains("discord", StringComparison.OrdinalIgnoreCase));
    }
}
