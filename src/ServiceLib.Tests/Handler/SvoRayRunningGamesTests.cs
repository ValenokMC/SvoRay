namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

// The hooks are static; each test puts back what it replaced.
#pragma warning disable TUnit0018

/// <summary>
/// The automatic choice of the fastest server holds its moves only while a game runs - not merely
/// while game mode is on, which owners leave on for good.
/// </summary>
[NotInParallel(nameof(SvoRayRunningGamesTests))]
public class SvoRayRunningGamesTests : IDisposable
{
    private static readonly IReadOnlyList<string> Folders =
    [
        "D:/Games/Steam/",
        "C:/Program Files/Riot Games/",
        "E:/MyGames/Custom Game/",
    ];

    private readonly Func<IReadOnlyList<string>> _readProcesses = SvoRayRunningGames.ReadProcessPaths;
    private readonly Func<IEnumerable<string>?, IReadOnlyList<string>> _findFolders = SvoRayRunningGames.FindFolders;

    public SvoRayRunningGamesTests() => SvoRayRunningGames.Reset();

    public void Dispose()
    {
        SvoRayRunningGames.ReadProcessPaths = _readProcesses;
        SvoRayRunningGames.FindFolders = _findFolders;
        SvoRayRunningGames.Reset();
    }

    [Test]
    public void FindRunning_ShouldSeeAGameInsideAGameFolder()
    {
        SvoRayRunningGames.FindRunning([@"C:\Windows\explorer.exe", @"d:\games\steam\steamapps\common\Some Game\game.exe"], Folders)
            .Should().BeTrue("Windows reports backslashes and its own case");
        SvoRayRunningGames.FindRunning([@"E:\MyGames\Custom Game\bin\play.exe"], Folders).Should().BeTrue();
    }

    [Test]
    public void FindRunning_ShouldNotCountLaunchersThatRunAllDay()
    {
        SvoRayRunningGames.FindRunning(
            [
                @"D:\Games\Steam\steam.exe",
                @"D:\Games\Steam\bin\cef\cef.win7x64\steamwebhelper.exe",
                @"C:\Program Files\Riot Games\Riot Client\RiotClientServices.exe",
                @"C:\Program Files\Riot Games\Riot Client\RiotClientUxRender.exe",
            ], Folders)
            .Should().BeFalse();
    }

    [Test]
    public void FindRunning_ShouldIgnoreProgramsOutsideTheFolders()
    {
        SvoRayRunningGames.FindRunning([@"C:\Program Files\Browser\browser.exe", @"D:\Games\SteamBackup\game.exe", ""], Folders)
            .Should().BeFalse("a folder entry ends in a slash, so a sibling with a longer name is not inside it");
        SvoRayRunningGames.FindRunning([@"D:\Games\Steam\steamapps\common\Some Game\game.exe"], []).Should().BeFalse();
    }

    [Test]
    public void IsAnyRunning_ShouldReadTheFoldersOnceAnHour()
    {
        var lookups = 0;
        SvoRayRunningGames.FindFolders = _ =>
        {
            lookups++;
            return Folders;
        };
        SvoRayRunningGames.ReadProcessPaths = () => [@"E:\MyGames\Custom Game\play.exe"];
        var start = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

        SvoRayRunningGames.IsAnyRunning(["E:/MyGames/Custom Game"], start).Should().BeTrue();
        SvoRayRunningGames.IsAnyRunning(["E:/MyGames/Custom Game"], start.AddMinutes(30)).Should().BeTrue();
        lookups.Should().Be(1, "the registry and launcher files are not read every round");

        SvoRayRunningGames.IsAnyRunning(["E:/MyGames/Custom Game"], start.AddMinutes(61)).Should().BeTrue();
        SvoRayRunningGames.IsAnyRunning(["E:/Other"], start.AddMinutes(62)).Should().BeTrue();
        lookups.Should().Be(3, "an hour later, or with other folders of the user's, they are read again");
    }

    [Test]
    public void IsAnyRunning_ShouldSayNoWhenReadingFails()
    {
        SvoRayRunningGames.FindFolders = _ => Folders;
        SvoRayRunningGames.ReadProcessPaths = () => throw new InvalidOperationException();

        SvoRayRunningGames.IsAnyRunning(null, DateTime.UtcNow).Should().BeFalse();
    }
}
