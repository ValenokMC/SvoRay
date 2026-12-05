namespace ServiceLib.Common;

/// <summary>Stored times are compared in more than one place; a time in the future counts as expired.</summary>
public static class SvoRayClock
{
    /// <summary>
    /// Whether <paramref name="intervalSeconds"/> has passed since <paramref name="stamp"/> (Unix seconds).
    /// A stamp in the future (a clock that was wrong when it was written) is expired too, or it
    /// would hold the action back until the real time caught up. A zero stamp is "never done".
    /// </summary>
    public static bool IsExpired(long stamp, long now, long intervalSeconds)
    {
        return stamp > now || now - stamp >= intervalSeconds;
    }
}

/// <summary>
/// Reads and writes the settings file so that a crash or power loss never leaves it empty or
/// half-written: the new content goes to a temp file that is flushed to disk, then replaces the
/// file, and the previous version stays next to it as <c>.bak</c>.
/// </summary>
public static class SvoRayConfigFile
{
    public const string BackupSuffix = ".bak";
    private static readonly string _tag = "SvoRayConfigFile";

    /// <summary>Writes <paramref name="content"/> to <paramref name="path"/> atomically. Callers hold their own lock.</summary>
    public static void WriteAtomic(string path, string content)
    {
        if (!SvoRayPaths.IsLocalPath(path))
        {
            throw new ArgumentException("The settings file must be on a local drive.", nameof(path));
        }

        var temp = $"{path}_temp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = new UTF8Encoding(false).GetBytes(content);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }

        var current = new FileInfo(path);
        if (current.Exists && current.Length > 0)
        {
            File.Replace(temp, path, path + BackupSuffix, true);
        }
        else
        {
            // Nothing worth keeping as the backup (a missing or empty file would overwrite a good one).
            File.Move(temp, path, true);
        }
    }

    public enum EReadState
    {
        /// <summary>No file and no backup: a first run.</summary>
        Missing,

        Ok,

        /// <summary>The file or its backup exists but neither can be used.</summary>
        Failed,
    }

    /// <summary>
    /// The settings from <paramref name="path"/>; when the file is missing, empty or not valid it
    /// is restored from the <c>.bak</c> (the broken file is kept as <c>.broken</c>).
    /// </summary>
    public static (Config? Config, EReadState State, bool Restored) Read(string path)
    {
        if (!SvoRayPaths.IsLocalPath(path))
        {
            return (null, EReadState.Failed, false);
        }

        var (config, exists) = TryParse(path);
        if (config != null)
        {
            return (config, EReadState.Ok, false);
        }

        var backupPath = path + BackupSuffix;
        var (backup, backupExists) = TryParse(backupPath);
        if (backup == null)
        {
            return (null, exists || backupExists ? EReadState.Failed : EReadState.Missing, false);
        }

        try
        {
            if (exists)
            {
                File.Copy(path, path + ".broken", true);
            }
            File.Copy(backupPath, path, true);
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
        }
        Logging.SaveLog($"{_tag}: {Path.GetFileName(path)} was missing or damaged, restored from the backup");
        return (backup, EReadState.Ok, true);
    }

    private static (Config? Config, bool Exists) TryParse(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return (null, false);
            }
            return (JsonUtils.Deserialize<Config>(File.ReadAllText(path)), true);
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
            return (null, true);
        }
    }
}

/// <summary>Removes downloaded update installers that are no longer needed, and nothing else.</summary>
public static class SvoRayInstallerCleanup
{
    private static readonly string _tag = "SvoRayInstallerCleanup";

    /// <summary>
    /// Deletes every <c>SvoRay-*-setup.exe</c> under <paramref name="folder"/> except
    /// <paramref name="keepName"/>, descending into real folders only: a junction or symbolic
    /// link (which may lead anywhere) is neither entered nor deleted through, and a file that
    /// is a link is left alone.
    /// </summary>
    public static void Clean(string folder, string? keepName)
    {
        try
        {
            if (!Directory.Exists(folder) || IsReparsePoint(folder))
            {
                return;
            }
            CleanFolder(folder, keepName);
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"{_tag}: {ex.GetType().Name}");
        }
    }

    private static void CleanFolder(string folder, string? keepName)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "SvoRay-*-setup.exe"))
        {
            if (string.Equals(Path.GetFileName(file), keepName, StringComparison.OrdinalIgnoreCase)
                || IsReparsePoint(file))
            {
                continue;
            }
            try
            {
                File.Delete(file);
            }
            catch (Exception ex)
            {
                // Still running as the installer, for one: left for the next time.
                Logging.SaveLog($"{_tag}: could not delete {Path.GetFileName(file)}: {ex.GetType().Name}");
            }
        }

        foreach (var sub in Directory.EnumerateDirectories(folder))
        {
            if (!IsReparsePoint(sub))
            {
                CleanFolder(sub, keepName);
            }
        }
    }

    private static bool IsReparsePoint(string path)
    {
        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }
}

/// <summary>Decides at startup whether a system proxy left by an earlier run must be cleared.</summary>
public static class SvoRaySysProxyConsistency
{
    /// <summary>
    /// True when SvoRay does not manage the system proxy in the current mode (it is set to
    /// "clear", not "set", PAC or "leave unchanged") but the system proxy is still on and points
    /// at one of SvoRay's local ports, as it does after a crash or a power loss in proxy mode.
    /// </summary>
    public static bool ShouldClear(ESysProxyType mode, bool proxyEnabled, string? proxyServer, int basePort)
    {
        if (mode != ESysProxyType.ForcedClear || !proxyEnabled || proxyServer.IsNullOrEmpty() || basePort <= 0)
        {
            return false;
        }

        // "127.0.0.1:10808" or "http=127.0.0.1:10810;socks=127.0.0.1:10808"
        foreach (var part in proxyServer.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var address = part.Contains('=') ? part[(part.IndexOf('=') + 1)..] : part;
            var colon = address.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(address[(colon + 1)..], out var port))
            {
                continue;
            }
            var host = address[..colon];
            if ((host == Global.Loopback || host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                && port >= basePort && port < basePort + 10)
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>A damaged settings database is set aside instead of stopping the app; a daily backup is kept.</summary>
public static class SvoRayDatabaseGuard
{
    public const int BackupsToKeep = 3;
    private static readonly string _tag = "SvoRayDatabaseGuard";

    /// <summary>
    /// Run before the database is opened. A file that is not a usable SQLite database is moved to
    /// <c>.broken-yyyyMMdd</c> so the app starts with a new, empty one; a good one is copied to
    /// <c>.bak-yyyyMMdd</c> once a day, newest <see cref="BackupsToKeep"/> kept.
    /// </summary>
    public static void Prepare(string dbPath, DateTime today)
    {
        try
        {
            var info = new FileInfo(dbPath);
            if (!info.Exists || info.Length == 0)
            {
                return;
            }

            var stamp = today.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
            if (!IsHealthy(dbPath))
            {
                File.Move(dbPath, $"{dbPath}.broken-{stamp}", true);
                DeleteIfExists(dbPath + "-wal");
                DeleteIfExists(dbPath + "-shm");
                Logging.SaveLog($"{_tag}: the database was damaged, kept aside and started anew");
                return;
            }

            var backup = $"{dbPath}.bak-{stamp}";
            if (!File.Exists(backup))
            {
                File.Copy(dbPath, backup, false);
                Rotate(dbPath);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"{_tag}: {ex.GetType().Name}");
        }
    }

    private static void Rotate(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath)!;
        var old = Directory.EnumerateFiles(dir, Path.GetFileName(dbPath) + ".bak-*")
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .Skip(BackupsToKeep)
            .ToList();
        foreach (var file in old)
        {
            DeleteIfExists(file);
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static bool IsHealthy(string dbPath)
    {
        try
        {
            using var db = new SQLiteConnection(dbPath, false);
            return string.Equals(db.ExecuteScalar<string>("PRAGMA quick_check"), "ok", StringComparison.OrdinalIgnoreCase);
        }
        catch (SQLiteException ex) when (ex.Result is SQLite3.Result.NonDBFile or SQLite3.Result.Corrupt)
        {
            return false;
        }
        catch (Exception ex)
        {
            // Locked, no access, ...: not proof of damage, so the file is left alone.
            Logging.SaveLog($"{_tag}: check skipped: {ex.GetType().Name}");
            return true;
        }
    }
}
