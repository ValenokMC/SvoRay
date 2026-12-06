using ServiceLib.Handler;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>The rows of the "found automatically" list and the folder lines of the game mode group.</summary>
[NotInParallel(nameof(SvoRayFoundGamesTests))]
public class SvoRayFoundGamesTests
{
    private static SvoRayGameFolder Folder(string path, string source, ESvoRayGameFolderKind kind = ESvoRayGameFolderKind.Game, string? name = null)
        => new(path.Replace('\\', '/') + "/", path, source, kind, name);

    private static SvoRayFolderLine There(string path) => new(path, Exists: true);

    [Test]
    public void FoundGames_ShouldShowThePathOfEveryFolder()
    {
        var rows = SvoRayGames.FoundGames(
        [
            Folder(@"D:\Games\Epic\Some Game", "Epic Games"),
            Folder(@"D:\Games\Riot Games\Other Game", "Riot Games"),
        ], There);

        rows.Should().HaveCount(2);
        rows[0].Name.Should().Be("Other Game");
        rows[0].Detail.Should().Be("Riot Games");
        rows[0].Folders.Should().Equal(new SvoRayFolderLine(@"D:\Games\Riot Games\Other Game", true));
        rows[1].Name.Should().Be("Some Game");
        rows[1].Folders.Should().Equal(new SvoRayFolderLine(@"D:\Games\Epic\Some Game", true));
        rows.SelectMany(row => row.Folders).Should().OnlyContain(line => line.State.Length == 0);
    }

    [Test]
    public void FoundGames_ShouldKeepTheFoldersOfOneLibraryInOneRow_SortedByPath()
    {
        var rows = SvoRayGames.FoundGames(
        [
            Folder(@"F:\SteamLibrary\steamapps\common", "Steam", ESvoRayGameFolderKind.Library),
            Folder(@"C:\Program Files (x86)\Steam", "Steam", ESvoRayGameFolderKind.Launcher),
            Folder(@"E:\SteamLibrary\steamapps\common", "Steam", ESvoRayGameFolderKind.Library),
            Folder(@"D:\Games\Mine", "", ESvoRayGameFolderKind.Custom),
        ], There);

        // The order of the rows follows the names, which depend on the language.
        rows.Select(row => row.Kind).Should().BeEquivalentTo([ESvoRayGameFolderKind.Launcher, ESvoRayGameFolderKind.Library]);
        var library = rows.Single(row => row.Kind == ESvoRayGameFolderKind.Library);
        library.Name.Should().Be(string.Format(ResUI.SvoRayGameLibraryName, "Steam"));
        library.Folders.Select(line => line.Path).Should().Equal(
            @"E:\SteamLibrary\steamapps\common",
            @"F:\SteamLibrary\steamapps\common");
        // The user's own folders have a list of their own; nothing found is dropped.
        rows.SelectMany(row => row.Folders).Should().HaveCount(3);
    }

    [Test]
    public void FoundGames_ShouldNotMergeGamesOfTheSameNameFromDifferentLaunchers()
    {
        var rows = SvoRayGames.FoundGames(
        [
            Folder(@"D:\Epic\Same Game", "Epic Games"),
            Folder(@"D:\Steam\steamapps\common\Same Game", "Steam"),
        ], There);

        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(row => row.Folders.Count == 1);
    }

    [Test]
    public void FoundGames_ShouldMarkAFolderThatIsGone()
    {
        var rows = SvoRayGames.FoundGames(
            [Folder(@"D:\Games\Gone", "GOG"), Folder(@"D:\Games\Here", "GOG")],
            path => new SvoRayFolderLine(path, Exists: !path.EndsWith("Gone", StringComparison.Ordinal)));

        var gone = rows.Single(row => row.Name == "Gone").Folders.Single();
        gone.Exists.Should().BeFalse();
        gone.State.Should().Be(ResUI.SvoRayFolderNotFound);
        gone.Path.Should().Be(@"D:\Games\Gone");
        rows.Single(row => row.Name == "Here").Folders.Single().State.Should().BeEmpty();
    }

    [Test]
    public void FolderLine_Check_ShouldFollowTheFolderOnDisk()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "svoray-found-games-tests", Guid.NewGuid().ToString("N"));
        var game = Directory.CreateDirectory(Path.Combine(root, "Some Game")).FullName;
        try
        {
            var line = SvoRayFolderLine.Check(game);
            line.Path.Should().Be(game);
            line.Exists.Should().Be(OperatingSystem.IsWindows());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        var missing = SvoRayFolderLine.Check(game);
        missing.Exists.Should().BeFalse();
        missing.State.Should().Be(ResUI.SvoRayFolderNotFound);
        SvoRayFolderLine.Check(@"\\attacker\share\Games").Exists.Should().BeFalse();
    }
}
