using System.Xml.Linq;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace ServiceLib.Handler;

/// <summary>Why a folder the user picked is or is not used by game mode.</summary>
public enum ESvoRayFolderCheck
{
    Ok,

    /// <summary>The folder does not exist (any more).</summary>
    Missing,

    /// <summary>
    /// A drive root, Windows, a whole Program Files, the user profile and the like: far more
    /// than games would leave the VPN.
    /// </summary>
    TooBroad,

    /// <summary>SvoRay's own program or data folder, or a folder that contains one of them.</summary>
    SvoRay,
}

/// <summary>What a folder of the game mode rule is, so the Routing page can name it.</summary>
public enum ESvoRayGameFolderKind
{
    /// <summary>One game's own folder, named after the folder.</summary>
    Game,

    /// <summary>A launcher's library: every game installed into it.</summary>
    Library,

    /// <summary>The launcher program itself, with the default library it may hold.</summary>
    Launcher,

    /// <summary>An anti-cheat service that runs from outside the game folder.</summary>
    AntiCheat,

    /// <summary>A folder the user added by hand.</summary>
    Custom,
}

/// <summary>A folder one source reported, before it is checked against the disk.</summary>
/// <param name="Path">As the source wrote it.</param>
/// <param name="Source">The launcher or vendor that reported it ("Steam", "Epic Games"); empty for the user's own folders.</param>
/// <param name="Name">A name to show instead of the one the kind gives.</param>
public readonly record struct SvoRayGameCandidate(
    string Path,
    string Source,
    ESvoRayGameFolderKind Kind = ESvoRayGameFolderKind.Game,
    string? Name = null);

/// <summary>
/// One folder of the game mode rule: the entry the routing gets and what the Routing page shows
/// for it. Both come from the same <see cref="SvoRayGames.FindGameFolderDetails"/> result, so
/// the page cannot list a folder the rule does not have.
/// </summary>
/// <param name="Entry">The rule entry: forward slashes and a trailing slash, as Xray matches it.</param>
/// <param name="Path">The final path on disk, with backslashes, for the tooltip.</param>
/// <param name="FixedName">A name the source gave; otherwise <see cref="Name"/> follows the kind.</param>
public sealed record SvoRayGameFolder(
    string Entry,
    string Path,
    string Source,
    ESvoRayGameFolderKind Kind,
    string? FixedName = null)
{
    public bool IsCustom => Kind == ESvoRayGameFolderKind.Custom;

    /// <summary>The game, the library or the launcher; the folder's own name when nothing better is known.</summary>
    public string Name => FixedName ?? Kind switch
    {
        ESvoRayGameFolderKind.Library => string.Format(ResUI.SvoRayGameLibraryName, Source),
        ESvoRayGameFolderKind.Launcher or ESvoRayGameFolderKind.AntiCheat when Source.IsNotEmpty() => Source,
        _ => FolderName,
    };

    /// <summary>The line under the name: which launcher found a game, or what kind of folder it is.</summary>
    public string Detail
    {
        get
        {
            var detail = Kind switch
            {
                ESvoRayGameFolderKind.Game => Source,
                ESvoRayGameFolderKind.Library => ResUI.SvoRayGameKindLibrary,
                ESvoRayGameFolderKind.Launcher => ResUI.SvoRayGameKindLauncher,
                ESvoRayGameFolderKind.AntiCheat => ResUI.SvoRayGameKindAntiCheat,
                _ => "",
            };
            return string.Equals(detail, Name, StringComparison.OrdinalIgnoreCase) ? "" : detail;
        }
    }

    private string FolderName
    {
        get
        {
            var name = System.IO.Path.GetFileName(Path.TrimEnd('\\', '/'));
            return name.IsNullOrEmpty() ? Path : name;
        }
    }
}

/// <summary>
/// One folder as the game mode group of the Routing page shows it: the path, and whether it can
/// be opened in Explorer (<see cref="SvoRayFolderOpener"/>), which also says it is still there.
/// </summary>
public sealed record SvoRayFolderLine(string Path, bool Exists)
{
    /// <summary>A line for <paramref name="path"/>, checked on disk. Touches the disk: off the UI thread for long lists.</summary>
    public static SvoRayFolderLine Check(string path) => new(path, SvoRayFolderOpener.Normalize(path) is not null);

    /// <summary>The mark of a folder that is gone; empty while it is there.</summary>
    public string State => Exists ? "" : ResUI.SvoRayFolderNotFound;
}

/// <summary>
/// A game, a library, a launcher or an anti-cheat service of the "found automatically" list,
/// with every folder of it: one Steam library per drive is one row with a line for each drive.
/// </summary>
public sealed record SvoRayFoundGame(
    string Name,
    string Detail,
    ESvoRayGameFolderKind Kind,
    IReadOnlyList<SvoRayFolderLine> Folders);

/// <summary>
/// The system folders the game sources read from. A record so tests can point every source at
/// a scratch folder instead of the real machine.
/// </summary>
public sealed record SvoRayGameLocations
{
    public string ProgramData { get; init; } = "";
    public string LocalAppData { get; init; } = "";
    public string ProgramFiles { get; init; } = "";
    public string ProgramFilesX86 { get; init; } = "";
    public string CommonFilesX86 { get; init; } = "";
    public string SystemDrive { get; init; } = "";

    /// <summary>Roots of the fixed drives, such as <c>C:\</c>; Xbox can keep games on each.</summary>
    public IReadOnlyList<string> FixedDrives { get; init; } = [];

    public static SvoRayGameLocations Current()
    {
        return new SvoRayGameLocations
        {
            ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            ProgramFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            CommonFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
            SystemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\",
            FixedDrives = FixedDriveRoots(),
        };
    }

    private static List<string> FixedDriveRoots()
    {
        try
        {
            return DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .Select(d => d.RootDirectory.FullName)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

/// <summary>
/// Finds where games live on this PC, for the simple screen's game mode: everything started from
/// these folders leaves the tunnel, so a match runs with the ping of the user's own connection
/// while Discord and the browser stay on the VPN.
/// </summary>
/// <remarks>
/// Domain rules cannot do this. A game talks to its servers over UDP by address, with no name a
/// rule could match, so the only reliable handle is the process that opened the socket. Xray
/// matches a rule entry ending in <c>/</c> as a folder prefix against the full image path, which
/// covers every game in a library without knowing their executables.
/// <para>
/// ⚠️ Xray compares case-sensitively against the path Windows reports for the process
/// (QueryFullProcessImageName), which is the final path on disk: real letter case, junctions and
/// symbolic links resolved. Every folder is therefore turned into its final path first; Steam,
/// for one, stores library paths lower-cased, and a rule built from that text would never fire.
/// </para>
/// <para>
/// Every source is read on its own and a failure only drops that source: a broken launcher
/// install must never stop the VPN from connecting. Logs name the source and the error type,
/// never a path - folder names say what someone plays.
/// </para>
/// </remarks>
public static class SvoRayGames
{
    /// <summary>
    /// Launchers and anti-cheat services that run from outside a game folder. Xray compares the
    /// bare name without <c>.exe</c>, case-sensitively, so they are spelled as the files are.
    /// </summary>
    public static IReadOnlyList<string> ProcessNames { get; } =
    [
        "steam.exe",
        "steamwebhelper.exe",
        "steamservice.exe",
        "EpicGamesLauncher.exe",
        "EpicWebHelper.exe",
        "EADesktop.exe",
        "EABackgroundService.exe",
        "Battle.net.exe",
        "RiotClientServices.exe",
        "RiotClientUx.exe",
        "vgc.exe",
        "upc.exe",
        "UbisoftConnect.exe",
        "GalaxyClient.exe",
        "FACEIT.exe",
        "faceitservice.exe",
    ];

    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>
    /// Folder entries for the routing rule, each ending in <c>/</c> and spelled as Windows reports
    /// process paths. Empty on systems other than Windows.
    /// </summary>
    public static List<string> FindGameFolders(IEnumerable<string>? customFolders = null)
    {
        return FindGameFolderDetails(customFolders).Select(folder => folder.Entry).ToList();
    }

    /// <summary>
    /// The folders of the game mode rule with where each came from: what
    /// <see cref="FindGameFolders"/> gives the routing, entry for entry, so the Routing page can
    /// show exactly what leaves the VPN. Reads the registry and launcher files: call it off the
    /// UI thread.
    /// </summary>
    public static List<SvoRayGameFolder> FindGameFolderDetails(IEnumerable<string>? customFolders = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        var locations = SvoRayGameLocations.Current();
        var candidates = FindFileSystemCandidates(locations);
        Collect("steam", candidates, FindSteamFolders);
        // Method groups, not lambdas: the platform analyzer sees the Windows check only then.
        Collect("gog", candidates, FindGogFolders);
        Collect("ubisoft", candidates, FindUbisoftFolders);
        Collect("hoyoplay", candidates, FindHoYoPlayFolders);
        Collect("uninstall", candidates, FindUninstallFolders);

        // Folders the user added by hand, for games no launcher reports. Last, so a folder a
        // launcher reported too keeps the launcher's name.
        foreach (var folder in customFolders ?? [])
        {
            if (CheckCustomFolder(folder) == ESvoRayFolderCheck.Ok)
            {
                candidates.Add(new SvoRayGameCandidate(folder, "", ESvoRayGameFolderKind.Custom));
            }
        }

        return BuildFolders(candidates);
    }

    /// <summary>
    /// The folders of a <see cref="FindGameFolderDetails"/> result that SvoRay found on its own,
    /// for the Routing page: without the user's own folders (listed apart, with their remove
    /// buttons) and sorted by name.
    /// </summary>
    public static List<SvoRayGameFolder> FoundAutomatically(IEnumerable<SvoRayGameFolder> folders)
    {
        return folders
            .Where(folder => !folder.IsCustom)
            .OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(folder => folder.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The rows of the "found automatically" list: <see cref="FoundAutomatically"/> with the
    /// folders of one game, library or launcher (same name, line under it and kind) together in
    /// one row, each folder with its path and whether it is still there. Every folder of the rule
    /// stays in the list; nothing is dropped. <paramref name="check"/> is
    /// <see cref="SvoRayFolderLine.Check"/> unless a test gives its own.
    /// </summary>
    public static List<SvoRayFoundGame> FoundGames(IEnumerable<SvoRayGameFolder> folders, Func<string, SvoRayFolderLine>? check = null)
    {
        check ??= SvoRayFolderLine.Check;
        return FoundAutomatically(folders)
            .GroupBy(folder => (Name: folder.Name.ToUpperInvariant(), Detail: folder.Detail.ToUpperInvariant(), folder.Kind))
            .Select(group =>
            {
                var first = group.First();
                return new SvoRayFoundGame(first.Name, first.Detail, first.Kind,
                    group.Select(folder => check(folder.Path)).ToList());
            })
            .ToList();
    }

    /// <summary>
    /// Everything that comes from files and folders rather than the registry: the default install
    /// roots of the launchers, their own records of where games went, Xbox game roots on every
    /// drive, Roblox, and the anti-cheat services that run outside game folders.
    /// </summary>
    public static List<SvoRayGameCandidate> FindFileSystemCandidates(SvoRayGameLocations at)
    {
        var candidates = new List<SvoRayGameCandidate>();
        Collect("known roots", candidates, () => KnownRoots(at));
        Collect("epic", candidates, () => Games(FindEpicFolders(at), "Epic Games"));
        Collect("riot", candidates, () => Games(FindRiotFolders(at), "Riot Games"));
        Collect("battle.net", candidates, () => Games(FindBattleNetFolders(at), "Battle.net"));
        Collect("lesta", candidates, () => FindLestaFolders(at));
        Collect("xbox", candidates, () => FindXboxFolders(at));
        return candidates;
    }

    /// <summary>
    /// Default install roots, plus services that live apart from the games they protect. Each one
    /// was checked against the vendor's own documentation or open-source launcher code (Playnite,
    /// GameFinder); see docs/RELEASE_NOTES_0.5.0_RU.md.
    /// </summary>
    private static IEnumerable<SvoRayGameCandidate> KnownRoots(SvoRayGameLocations at)
    {
        const ESvoRayGameFolderKind library = ESvoRayGameFolderKind.Library;
        const ESvoRayGameFolderKind launcher = ESvoRayGameFolderKind.Launcher;
        const ESvoRayGameFolderKind antiCheat = ESvoRayGameFolderKind.AntiCheat;
        return
        [
            new(Path.Combine(at.ProgramFiles, "Epic Games"), "Epic Games", library),
            new(Path.Combine(at.ProgramFilesX86, "Epic Games"), "Epic Games", library),
            new(Path.Combine(at.ProgramFiles, "EA Games"), "EA app", library),
            new(Path.Combine(at.ProgramFiles, "Electronic Arts"), "EA app", library),
            new(Path.Combine(at.ProgramFilesX86, "Origin Games"), "Origin", library),
            new(Path.Combine(at.ProgramFilesX86, "Battle.net"), "Battle.net", launcher),
            new(Path.Combine(at.ProgramFilesX86, "Ubisoft", "Ubisoft Game Launcher"), "Ubisoft Connect", launcher),
            new(Path.Combine(at.ProgramFilesX86, "GOG Galaxy", "Games"), "GOG", library),
            new(Path.Combine(at.SystemDrive, "Riot Games"), "Riot Games", library),
            new(Path.Combine(at.SystemDrive, "XboxGames"), "Xbox", library),
            // Roblox installs per user, a new "version-..." folder for every update.
            new(Path.Combine(at.LocalAppData, "Roblox", "Versions"), "Roblox", Name: "Roblox"),
            new(Path.Combine(at.ProgramFilesX86, "Roblox", "Versions"), "Roblox", Name: "Roblox"),
            // Anti-cheat services start outside the game folder and talk to their own servers.
            new(Path.Combine(at.ProgramFilesX86, "EasyAntiCheat_EOS"), "Easy Anti-Cheat", antiCheat),
            new(Path.Combine(at.ProgramFilesX86, "EasyAntiCheat"), "Easy Anti-Cheat", antiCheat),
            new(Path.Combine(at.CommonFilesX86, "BattlEye"), "BattlEye", antiCheat),
        ];
    }

    /// <summary>Game folders one launcher reported.</summary>
    private static IEnumerable<SvoRayGameCandidate> Games(IEnumerable<string> paths, string source)
    {
        return paths.Select(path => new SvoRayGameCandidate(path, source));
    }

    #region Formats

    /// <summary>
    /// Library paths from Steam's <c>libraryfolders.vdf</c>: every <c>"path"</c> value, with the
    /// doubled backslashes of the format undone.
    /// </summary>
    public static List<string> ParseLibraryFolders(string? vdf)
    {
        if (vdf.IsNullOrEmpty())
        {
            return [];
        }

        return Regex.Matches(vdf!, "\"path\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase)
            .Select(m => m.Groups[1].Value.Replace(@"\\", @"\"))
            .Where(path => path.IsNotEmpty())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary><c>InstallLocation</c> of an Epic Games Launcher manifest (<c>*.item</c>, JSON).</summary>
    public static string? ParseEpicManifest(string? json)
    {
        if (json.IsNullOrEmpty())
        {
            return null;
        }
        try
        {
            return JsonNode.Parse(json!)?["InstallLocation"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// <c>product_install_full_path</c> of a Riot <c>*.product_settings.yaml</c>: a top-level
    /// <c>key: value</c> line, quoted or not, with forward slashes. Indented lines belong to
    /// nested maps and are ignored, so no YAML library is needed.
    /// </summary>
    public static string? ParseRiotProductSettings(string? yaml)
    {
        foreach (var line in (yaml ?? "").Split('\n'))
        {
            if (line.Length == 0 || char.IsWhiteSpace(line[0]) || !line.StartsWith("product_install_full_path:", StringComparison.Ordinal))
            {
                continue;
            }
            var value = line["product_install_full_path:".Length..].Trim().Trim('"', '\'');
            return value.IsNotEmpty() ? value : null;
        }
        return null;
    }

    /// <summary>
    /// Game folders from Riot's <c>RiotClientInstalls.json</c>: the keys of
    /// <c>associated_client</c>, which map each installed game to its Riot Client.
    /// </summary>
    public static List<string> ParseRiotClientInstalls(string? json)
    {
        if (json.IsNullOrEmpty())
        {
            return [];
        }
        try
        {
            return JsonNode.Parse(json!)?["associated_client"] is JsonObject map
                ? map.Select(pair => pair.Key).Where(key => key.IsNotEmpty()).ToList()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// Install paths from Battle.net's <c>product.db</c>, a protobuf message: repeated field 1
    /// is a product with its uid in field 1 and install data in field 3, whose field 1 is the
    /// path. The launcher's own components ("agent", "battle.net", "bna") are skipped. Battle.net
    /// does not write uninstall entries for every game, which is why this file is read at all.
    /// </summary>
    public static List<string> ParseBattleNetProductDb(byte[]? data)
    {
        var result = new List<string>();
        if (data is null)
        {
            return result;
        }

        foreach (var product in ReadField(data, 1))
        {
            var uid = ReadField(product, 1).Select(b => Encoding.UTF8.GetString(b)).FirstOrDefault();
            if (uid is null || uid.Equals("agent", StringComparison.OrdinalIgnoreCase)
                || uid.Equals("battle.net", StringComparison.OrdinalIgnoreCase)
                || uid.Equals("bna", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var path = ReadField(product, 3).SelectMany(install => ReadField(install, 1))
                .Select(b => Encoding.UTF8.GetString(b))
                .FirstOrDefault(p => p.IsNotEmpty());
            if (path is not null)
            {
                result.Add(path);
            }
        }
        return result;
    }

    /// <summary>
    /// Game roots from an Xbox app <c>.GamingRoot</c> file at a drive root: the bytes "RGBX", a
    /// 32-bit count, then that many NUL-terminated UTF-16 paths relative to the drive.
    /// </summary>
    public static List<string> ParseGamingRoot(byte[]? data)
    {
        var result = new List<string>();
        if (data is null || data.Length < 8 || Encoding.ASCII.GetString(data, 0, 4) != "RGBX")
        {
            return result;
        }

        var count = BitConverter.ToUInt32(data, 4);
        var position = 8;
        for (var i = 0; i < count && position + 1 < data.Length; i++)
        {
            var start = position;
            while (position + 1 < data.Length && (data[position] != 0 || data[position + 1] != 0))
            {
                position += 2;
            }
            var text = Encoding.Unicode.GetString(data, start, position - start);
            position += 2;
            if (text.IsNotEmpty())
            {
                result.Add(text);
            }
        }
        return result;
    }

    /// <summary>
    /// Game folders from the Lesta (or Wargaming) Game Center <c>preferences.xml</c>: every
    /// <c>application/games_manager/games/game/working_dir</c>.
    /// </summary>
    public static List<string> ParseLestaPreferences(string? xml)
    {
        if (xml.IsNullOrEmpty())
        {
            return [];
        }
        try
        {
            return XDocument.Parse(xml!)
                .Descendants("games_manager").Elements("games").Elements("game").Elements("working_dir")
                .Select(e => e.Value.Trim())
                .Where(v => v.IsNotEmpty())
                .ToList();
        }
        catch (System.Xml.XmlException)
        {
            return [];
        }
    }

    /// <summary>
    /// Whether an uninstall entry belongs to a game launcher whose games can sit anywhere:
    /// Blizzard games installed through Battle.net, EA app games and Rockstar games.
    /// </summary>
    public static bool IsGameUninstallEntry(string? publisher, string? uninstallString)
    {
        return UninstallEntrySource(publisher, uninstallString) is not null;
    }

    /// <summary>
    /// The launcher a game's uninstall entry belongs to (see <see cref="IsGameUninstallEntry"/>),
    /// or null for an entry that is not one of those games.
    /// </summary>
    public static string? UninstallEntrySource(string? publisher, string? uninstallString)
    {
        publisher = publisher?.Trim();
        if (string.Equals(publisher, "Blizzard Entertainment", StringComparison.OrdinalIgnoreCase)
            || (uninstallString?.Contains("Battle.net", StringComparison.OrdinalIgnoreCase) == true
                && uninstallString.Contains("--uid=", StringComparison.OrdinalIgnoreCase)))
        {
            return "Battle.net";
        }
        if (string.Equals(publisher, "Rockstar Games", StringComparison.OrdinalIgnoreCase))
        {
            return "Rockstar Games";
        }
        return publisher?.Contains("Electronic Arts", StringComparison.OrdinalIgnoreCase) == true ? "EA app" : null;
    }

    /// <summary>The length-delimited values of one field number in a protobuf message.</summary>
    private static IEnumerable<byte[]> ReadField(byte[] message, int wanted)
    {
        var position = 0;
        while (position < message.Length)
        {
            if (!TryReadVarint(message, ref position, out var key))
            {
                yield break;
            }

            var field = (int)(key >> 3);
            switch (key & 7)
            {
                case 0:
                    if (!TryReadVarint(message, ref position, out _))
                    {
                        yield break;
                    }
                    break;

                case 1:
                    position += 8;
                    break;

                case 2:
                    if (!TryReadVarint(message, ref position, out var length) || length > (ulong)(message.Length - position))
                    {
                        yield break;
                    }
                    if (field == wanted)
                    {
                        yield return message[position..(position + (int)length)];
                    }
                    position += (int)length;
                    break;

                case 5:
                    position += 4;
                    break;

                default:
                    yield break;
            }
        }
    }

    private static bool TryReadVarint(byte[] data, ref int position, out ulong value)
    {
        value = 0;
        for (var shift = 0; shift < 64 && position < data.Length; shift += 7)
        {
            var b = data[position++];
            value |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                return true;
            }
        }
        return false;
    }

    #endregion Formats

    #region Sources

    private static void Collect(string source, List<SvoRayGameCandidate> into, Func<IEnumerable<SvoRayGameCandidate>> read)
    {
        try
        {
            // Materialized here: the sources are lazy, and a failure must happen inside the try.
            into.AddRange(read().Where(candidate => candidate.Path.IsNotEmpty()).ToList());
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay game source '{source}' skipped: {ex.GetType().Name}");
        }
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<SvoRayGameCandidate> FindSteamFolders()
    {
        var steam = new[]
        {
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string,
        }.FirstOrDefault(path => SvoRayPaths.IsLocalPath(path) && Directory.Exists(path));
        if (steam is null)
        {
            return [];
        }

        // Steam itself: the client, its web helper and the default library under it.
        var result = new List<SvoRayGameCandidate> { new(steam, "Steam", ESvoRayGameFolderKind.Launcher) };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (SvoRayPaths.IsLocalPath(vdf) && File.Exists(vdf))
        {
            result.AddRange(ParseLibraryFolders(File.ReadAllText(vdf))
                .Select(lib => new SvoRayGameCandidate(Path.Combine(lib, "steamapps", "common"), "Steam", ESvoRayGameFolderKind.Library)));
        }
        return result;
    }

    private static IEnumerable<string> FindEpicFolders(SvoRayGameLocations at)
    {
        var manifests = Path.Combine(at.ProgramData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        return SvoRayPaths.IsLocalPath(manifests) && Directory.Exists(manifests)
            ? Directory.EnumerateFiles(manifests, "*.item").Select(f => ParseEpicManifest(SafeReadText(f))).OfType<string>().ToList()
            : [];
    }

    private static IEnumerable<string> FindRiotFolders(SvoRayGameLocations at)
    {
        var result = new List<string>();
        var riot = Path.Combine(at.ProgramData, "Riot Games");
        var metadata = Path.Combine(riot, "Metadata");
        if (SvoRayPaths.IsLocalPath(metadata) && Directory.Exists(metadata))
        {
            result.AddRange(Directory.EnumerateFiles(metadata, "*.product_settings.yaml", SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith("riot_client", StringComparison.OrdinalIgnoreCase))
                .Select(f => ParseRiotProductSettings(SafeReadText(f)))
                .OfType<string>());
        }
        result.AddRange(ParseRiotClientInstalls(SafeReadText(Path.Combine(riot, "RiotClientInstalls.json"))));
        return result;
    }

    private static IEnumerable<string> FindBattleNetFolders(SvoRayGameLocations at)
    {
        var db = Path.Combine(at.ProgramData, "Battle.net", "Agent", "product.db");
        return SvoRayPaths.IsLocalPath(db) && File.Exists(db) ? ParseBattleNetProductDb(File.ReadAllBytes(db)) : [];
    }

    private static IEnumerable<SvoRayGameCandidate> FindLestaFolders(SvoRayGameLocations at)
    {
        return new[]
            {
                (File: Path.Combine(at.ProgramData, "Lesta", "GameCenter", "preferences.xml"), Source: "Lesta Game Center"),
                (File: Path.Combine(at.ProgramData, "Wargaming.net", "GameCenter", "preferences.xml"), Source: "Wargaming Game Center"),
            }
            .SelectMany(center => Games(ParseLestaPreferences(SafeReadText(center.File)), center.Source))
            .ToList();
    }

    /// <summary>
    /// Folders the Xbox app installs PC games into: one per drive, listed in that drive's
    /// <c>.GamingRoot</c>. Never <c>WindowsApps</c> - every Store app lives there, not just games.
    /// </summary>
    private static IEnumerable<SvoRayGameCandidate> FindXboxFolders(SvoRayGameLocations at)
    {
        var result = new List<SvoRayGameCandidate>();
        foreach (var drive in at.FixedDrives)
        {
            var file = Path.Combine(drive, ".GamingRoot");
            if (SvoRayPaths.IsLocalPath(file) && File.Exists(file))
            {
                result.AddRange(ParseGamingRoot(File.ReadAllBytes(file)).Select(relative =>
                    new SvoRayGameCandidate(Path.Combine(drive, relative.TrimStart('\\', '/')), "Xbox", ESvoRayGameFolderKind.Library)));
            }
        }
        return result;
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<SvoRayGameCandidate> FindGogFolders()
    {
        return Games(SubkeyValues(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\GOG.com\Games", "path"), "GOG");
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<SvoRayGameCandidate> FindUbisoftFolders()
    {
        // Ubisoft writes forward slashes, often with one at the end.
        return SubkeyValues(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Ubisoft\Launcher\Installs", "InstallDir")
            .Concat(SubkeyValues(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Ubisoft\Launcher\Installs", "InstallDir"))
            .Select(path => new SvoRayGameCandidate(path.Replace('/', '\\').TrimEnd('\\'), "Ubisoft Connect"))
            .ToList();
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<SvoRayGameCandidate> FindHoYoPlayFolders()
    {
        return Games(SubkeyValues(RegistryHive.CurrentUser, RegistryView.Default, @"SOFTWARE\Cognosphere\HYP\1_0", "GameInstallPath")
            .Concat(SubkeyValues(RegistryHive.CurrentUser, RegistryView.Default, @"SOFTWARE\miHoYo\HYP\1_1", "GameInstallPath")), "HoYoPlay")
            .ToList();
    }

    /// <summary>
    /// Install folders from the uninstall entries of launchers that put games anywhere (both
    /// registry views, both hives - some games register only under one of them).
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static IEnumerable<SvoRayGameCandidate> FindUninstallFolders()
    {
        var result = new List<SvoRayGameCandidate>();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(UninstallKey);
                if (root is null)
                {
                    continue;
                }
                foreach (var name in root.GetSubKeyNames())
                {
                    using var entry = root.OpenSubKey(name);
                    var location = (entry?.GetValue("InstallLocation") as string)?.Trim().Trim('"');
                    if (location.IsNotEmpty()
                        && UninstallEntrySource(entry!.GetValue("Publisher") as string, entry.GetValue("UninstallString") as string) is { } source)
                    {
                        result.Add(new SvoRayGameCandidate(location!, source));
                    }
                }
            }
        }
        return result;
    }

    [SupportedOSPlatform("windows")]
    private static List<string> SubkeyValues(RegistryHive hive, RegistryView view, string path, string valueName)
    {
        using var root = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(path);
        if (root is null)
        {
            return [];
        }
        var result = new List<string>();
        foreach (var name in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(name);
            if (key?.GetValue(valueName) is string value && value.IsNotEmpty())
            {
                result.Add(value.Trim().Trim('"'));
            }
        }
        return result;
    }

    private static string? SafeReadText(string path)
    {
        try
        {
            return SvoRayPaths.IsLocalPath(path) && File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    #endregion Sources

    #region Folders

    /// <summary>
    /// Turns candidate paths into rule entries: only folders that exist and are not too broad, as
    /// their final path on disk, with forward slashes and a trailing slash, without duplicates or
    /// folders already covered by a parent in the list.
    /// </summary>
    public static List<string> BuildFolderEntries(IEnumerable<string> candidates)
    {
        return BuildFolders(candidates.Select(path => new SvoRayGameCandidate(path, ""))).Select(folder => folder.Entry).ToList();
    }

    /// <summary>
    /// <see cref="BuildFolderEntries(IEnumerable{string})"/> that keeps where each folder came
    /// from. Of two candidates for one folder the first is kept, and a folder inside another is
    /// dropped: the rule has only the outer one.
    /// </summary>
    public static List<SvoRayGameFolder> BuildFolders(IEnumerable<SvoRayGameCandidate> candidates)
    {
        var folders = candidates
            .Select(candidate => (Candidate: candidate, Final: ExactCase(candidate.Path)))
            .Where(item => item.Final is not null && !IsTooBroad(item.Final))
            .Select(item => new SvoRayGameFolder(
                item.Final!.Replace('\\', '/').TrimEnd('/') + "/",
                item.Final!.TrimEnd('\\', '/'),
                item.Candidate.Source,
                item.Candidate.Kind,
                item.Candidate.Name))
            .DistinctBy(folder => folder.Entry, StringComparer.Ordinal)
            .OrderBy(folder => folder.Entry.Length)
            .ToList();

        var result = new List<SvoRayGameFolder>();
        foreach (var folder in folders)
        {
            if (!result.Any(parent => folder.Entry.StartsWith(parent.Entry, StringComparison.Ordinal)))
            {
                result.Add(folder);
            }
        }
        return result;
    }

    /// <summary>
    /// Whether a folder the user picked can go into game mode. It must exist, be narrower than a
    /// system folder, and have nothing to do with SvoRay itself.
    /// </summary>
    public static ESvoRayFolderCheck CheckCustomFolder(string? path)
    {
        var final = ExactCase(path);
        if (final is null)
        {
            return ESvoRayFolderCheck.Missing;
        }
        if (IsTooBroad(final))
        {
            return ESvoRayFolderCheck.TooBroad;
        }

        var own = new[] { Utils.GetBaseDirectory(), Utils.StartupPath() }
            .Select(ExactCase)
            .OfType<string>();
        return own.Any(dir => IsSameOrInside(final, dir) || IsSameOrInside(dir, final))
            ? ESvoRayFolderCheck.SvoRay
            : ESvoRayFolderCheck.Ok;
    }

    /// <summary>
    /// A folder whose processes are far more than games: a drive root, anything inside Windows,
    /// Program Files or ProgramData as a whole, the user profile and its AppData roots, and Store
    /// apps (<c>WindowsApps</c>). Applied to every source, not only to the user's own folders: a
    /// launcher's uninstall entry can carry an install location as wide as "C:\Program Files".
    /// </summary>
    public static bool IsTooBroad(string? path)
    {
        if (path.IsNullOrEmpty())
        {
            return true;
        }

        string full;
        try
        {
            full = Path.GetFullPath(path!).TrimEnd('\\', '/');
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;
        }

        var root = (Path.GetPathRoot(full) ?? "").TrimEnd('\\', '/');
        if (full.Length <= root.Length)
        {
            return true;
        }
        if (full.Split('\\', '/').Any(part => part.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (windows.IsNotEmpty() && IsSameOrInside(full, windows))
        {
            return true;
        }

        var exact = new[]
        {
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonProgramFiles,
            Environment.SpecialFolder.CommonProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.Desktop,
            Environment.SpecialFolder.MyDocuments,
        }.Select(Environment.GetFolderPath).Where(p => p.IsNotEmpty());
        if (exact.Any(p => string.Equals(full, p.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // The parent of a user profile ("C:\Users") holds every user's programs.
        var profiles = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        return profiles.IsNotEmpty() && string.Equals(full, profiles!.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameOrInside(string path, string folder)
    {
        var p = path.TrimEnd('\\', '/') + "\\";
        var f = folder.TrimEnd('\\', '/') + "\\";
        return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The path as Windows reports a process started from it, or null when it does not exist:
    /// the final path (letter case from the disk, junctions and symbolic links resolved), which
    /// is what QueryFullProcessImageName returns. Falls back to rebuilding the letter case from
    /// directory listings where the final path cannot be read.
    /// </summary>
    public static string? ExactCase(string? path)
    {
        if (path.IsNullOrEmpty())
        {
            return null;
        }

        try
        {
            var full = Path.GetFullPath(path!);
            // Launcher records and the registry are not trusted: never touch a share or a device.
            if (!SvoRayPaths.IsLocalPath(full) || !Directory.Exists(full))
            {
                return null;
            }

            if (OperatingSystem.IsWindows() && FinalPath(full) is { } final)
            {
                // A symbolic link on a local drive can still lead to a share.
                return SvoRayPaths.IsLocalPath(final) ? final : null;
            }
            return WalkCase(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException)
        {
            return null;
        }
    }

    private static string? WalkCase(string full)
    {
        var root = Path.GetPathRoot(full)!;
        var current = root.Length >= 2 && root[1] == ':'
            ? char.ToUpperInvariant(root[0]) + root[1..]
            : root;

        var parts = full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (!SvoRayPaths.IsLocalPath(current))
            {
                return null;
            }
            var match = Directory.EnumerateDirectories(current)
                .Select(Path.GetFileName)
                .FirstOrDefault(name => string.Equals(name, part, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                return null;
            }
            current = Path.Combine(current, match);
        }
        return current;
    }

    [SupportedOSPlatform("windows")]
    private static string? FinalPath(string folder)
    {
        const uint FileReadAttributes = 0x80;
        const uint ShareAll = 0x7;
        const uint OpenExisting = 3;
        const uint BackupSemantics = 0x02000000;

        if (!SvoRayPaths.IsLocalPath(folder))
        {
            return null;
        }

        using var handle = CreateFileW(folder, FileReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new char[1024];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length)
        {
            return null;
        }

        var text = new string(buffer, 0, (int)length);
        if (text.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
        {
            return @"\\" + text[8..];
        }
        return text.StartsWith(@"\\?\", StringComparison.Ordinal) ? text[4..] : text;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] buffer, uint length, uint flags);

    #endregion Folders
}
