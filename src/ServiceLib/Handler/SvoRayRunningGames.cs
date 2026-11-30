namespace ServiceLib.Handler;

/// <summary>
/// Whether a game is running now: a process whose program lies in one of the game folders game
/// mode knows (<see cref="SvoRayGames.FindGameFolders"/>, the user's own folders included). The
/// automatic choice of the fastest server holds its moves while one is (<see cref="SvoRayAutoServer"/>):
/// a move closes open connections, and a match should not end for a few milliseconds.
/// </summary>
/// <remarks>
/// Launchers live in those folders too and run all day - and a launcher's folder takes in the
/// games installed under it - so their own programs (<see cref="SvoRayGames.ProcessNames"/> and
/// <see cref="LauncherHelpers"/>) do not count. The folder list reads the registry and launcher
/// files, so it is kept for <see cref="FolderCacheLifetime"/>; the process list is read each time,
/// one cheap query per process. Nothing here logs a path: folder names say what someone plays.
/// </remarks>
public static class SvoRayRunningGames
{
    public static readonly TimeSpan FolderCacheLifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// Launcher programs that run in the background from a game folder without a game, beyond
    /// those game mode already lists. Compared by file name, ignoring case.
    /// </summary>
    public static IReadOnlyList<string> LauncherHelpers { get; } =
    [
        "steamerrorreporter.exe",
        "EpicOnlineServicesHost.exe",
        "EpicOnlineServicesUserHelper.exe",
        "EALocalHostSvc.exe",
        "Agent.exe",
        "BlizzardError.exe",
        "RiotClientUxRender.exe",
        "RiotClientCrashHandler.exe",
        "UplayWebCore.exe",
        "UplayService.exe",
        "GalaxyClientService.exe",
        "GalaxyCommunication.exe",
        "GOG Galaxy Notifications Renderer.exe",
        "HYP.exe",
        "HYPHelper.exe",
        "lgc.exe",
        "lgc_renderer_host.exe",
    ];

    private static readonly HashSet<string> _notGames = new(
        SvoRayGames.ProcessNames.Concat(LauncherHelpers), StringComparer.OrdinalIgnoreCase);

    private static readonly Lock _lock = new();
    private static (string Key, DateTime At, IReadOnlyList<string> Entries)? _folders;

    /// <summary>The programs of the running processes, full paths; replaced in tests.</summary>
    public static Func<IReadOnlyList<string>> ReadProcessPaths { get; set; } = DefaultProcessPaths;

    /// <summary>The game folders as rule entries (forward slashes, trailing slash); replaced in tests.</summary>
    public static Func<IEnumerable<string>?, IReadOnlyList<string>> FindFolders { get; set; } =
        custom => SvoRayGames.FindGameFolders(custom);

    /// <summary>Whether a game is running. Reads the registry and processes: call it off the UI thread.</summary>
    public static bool IsAnyRunning(IEnumerable<string>? customFolders, DateTime now)
    {
        try
        {
            var folders = Folders(customFolders, now);
            return folders.Count > 0 && FindRunning(ReadProcessPaths(), folders);
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay running games: {ex.GetType().Name}");
            return false;
        }
    }

    /// <summary>Whether one of <paramref name="processPaths"/> is a game in one of <paramref name="folderEntries"/>.</summary>
    public static bool FindRunning(IEnumerable<string> processPaths, IReadOnlyList<string> folderEntries)
    {
        foreach (var path in processPaths)
        {
            if (path.IsNullOrEmpty() || _notGames.Contains(Path.GetFileName(path)))
            {
                continue;
            }
            var entry = path.Replace('\\', '/');
            if (folderEntries.Any(folder => entry.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Forgets the folder list; for tests and after the user's folders change.</summary>
    public static void Reset()
    {
        lock (_lock)
        {
            _folders = null;
        }
    }

    private static IReadOnlyList<string> Folders(IEnumerable<string>? customFolders, DateTime now)
    {
        var custom = customFolders?.ToList() ?? [];
        var key = string.Join('|', custom);
        lock (_lock)
        {
            if (_folders is { } cached && cached.Key == key && now - cached.At < FolderCacheLifetime)
            {
                return cached.Entries;
            }
        }
        var entries = FindFolders(custom);
        lock (_lock)
        {
            _folders = (key, now, entries);
        }
        return entries;
    }

    private static IReadOnlyList<string> DefaultProcessPaths()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }
        var paths = new List<string>();
        var buffer = new StringBuilder(1024);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id is 0 or 4)
                {
                    continue;
                }
                var handle = OpenProcess(ProcessQueryLimitedInformation, false, process.Id);
                if (handle == IntPtr.Zero)
                {
                    continue;
                }
                try
                {
                    buffer.Clear();
                    var size = buffer.Capacity;
                    if (QueryFullProcessImageName(handle, 0, buffer, ref size))
                    {
                        paths.Add(buffer.ToString(0, size));
                    }
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
        }
        return paths;
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
