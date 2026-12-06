namespace ServiceLib.Common;

/// <summary>What <see cref="SvoRayFolderOpener.Open"/> did with a folder.</summary>
public enum ESvoRayFolderOpen
{
    Opened,

    /// <summary>Not a folder on a local drive any more, or not a path SvoRay opens at all.</summary>
    NotFound,

    /// <summary>The folder is there, but Explorer could not be started.</summary>
    Failed,
}

/// <summary>
/// Opens a folder in Explorer for the user, the way <see cref="SvoRayUrlOpener"/> opens a page:
/// Explorer from the real Windows folder (<see cref="SvoRayUrlOpener.ExplorerPath"/>), started
/// not through the shell, with the folder as its only argument. The running Explorer opens the
/// window with the user's own rights; SvoRay's administrator rights are not handed on.
/// </summary>
/// <remarks>
/// The folders come from launcher records, the registry and the config, which SvoRay does not
/// control. Only a folder that exists on a local drive is opened, never a share, a device path, a
/// relative path or one with "." or ".." in it, and the path handed to Explorer is put together
/// again from the drive letter and the names of the folders as they are on disk, so nothing but
/// the folder itself can reach the command line.
/// </remarks>
public static class SvoRayFolderOpener
{
    /// <summary>Longer paths are refused; Explorer itself does not open most of them.</summary>
    public const int MaxLength = 1024;

    private const string _tag = "SvoRayFolderOpener";

    /// <summary>
    /// The folder as it is handed to Explorer, or null when it is not one SvoRay opens: it must
    /// be a fully qualified path on a local drive, written plainly (no "." or "..", no doubled
    /// separators, no characters Windows does not allow), not a whole drive, and it must exist,
    /// also after junctions and links are followed. The result is spelled as on disk, without a
    /// trailing separator.
    /// </summary>
    public static string? Normalize(string? folder)
    {
        // IsLocalPath first: it also makes sure the path is at least "X:\" long.
        if (folder is null || folder.Length > MaxLength
            || !SvoRayPaths.IsLocalPath(folder)
            || folder.Any(c => char.IsControl(c) || c is '"' or '*' or '?' or '<' or '>' or '|')
            || folder.IndexOf(':', 2) >= 0)
        {
            return null;
        }

        var written = folder.Replace('/', '\\').TrimEnd('\\');
        // Not a whole drive; no empty, "." or ".." part, and none Windows would quietly change
        // (a trailing dot or space).
        if (written.Length <= 3
            || written[3..].Split('\\').Any(part => part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ')))
        {
            return null;
        }
        string full;
        try
        {
            full = Path.GetFullPath(written);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
        // "." and "..", doubled separators and trailing dots or spaces all change on the way
        // through GetFullPath: such a path is not opened, whatever it would lead to.
        if (!string.Equals(full.TrimEnd('\\'), written, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // The final path: a junction or link on a local drive can still lead to a share.
        var final = SvoRayGames.ExactCase(written);
        return final is null ? null : FromDisk(final);
    }

    /// <summary>
    /// How <paramref name="folder"/> is opened: Explorer with the checked folder as its single
    /// argument, in quotes (Explorer reads a comma outside quotes as the end of the path), not
    /// through the shell, and without the variables SvoRay does not pass on. Null when the folder
    /// is refused.
    /// </summary>
    public static ProcessStartInfo? BuildStartInfo(string? folder)
    {
        var target = Normalize(folder);
        if (target is null)
        {
            return null;
        }

        // Normalize leaves no quote in the path and no separator at its end, so the quotes
        // cannot be closed early or escaped.
        var info = new ProcessStartInfo(SvoRayUrlOpener.ExplorerPath)
        {
            Arguments = $"\"{target}\"",
            UseShellExecute = false,
        };
        SvoRayProcessEnvironment.Scrub(info);
        return info;
    }

    /// <summary>Opens <paramref name="folder"/> in Explorer with the user's rights.</summary>
    public static ESvoRayFolderOpen Open(string? folder)
    {
        var info = BuildStartInfo(folder);
        if (info is null)
        {
            // Not the path: folder names say what someone plays.
            Logging.SaveLog($"{_tag}: a folder that is missing or not on a local drive was not opened");
            return ESvoRayFolderOpen.NotFound;
        }
        if (!SvoRayUrlOpener.CanOpen)
        {
            Logging.SaveLog($"{_tag}: Explorer was not found; the folder was not opened");
            return ESvoRayFolderOpen.Failed;
        }
        try
        {
            using var process = Process.Start(info);
            return ESvoRayFolderOpen.Opened;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Logging.SaveLog($"{_tag}: {ex.GetType().Name}");
            return ESvoRayFolderOpen.Failed;
        }
    }

    /// <summary>
    /// <paramref name="final"/> put together again from a drive letter and the names the file
    /// system lists for each folder on the way, or null when one of them is not there.
    /// </summary>
    private static string? FromDisk(string final)
    {
        string? path = null;
        for (var letter = 'A'; letter <= 'Z' && path is null; letter++)
        {
            if (char.ToUpperInvariant(final[0]) == letter && final.Length > 2 && final[1] == ':' && final[2] == '\\')
            {
                path = $@"{letter}:\";
            }
        }
        if (path is null)
        {
            return null;
        }

        try
        {
            foreach (var part in final[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                var name = Directory.EnumerateDirectories(path)
                    .Select(Path.GetFileName)
                    .FirstOrDefault(found => string.Equals(found, part, StringComparison.OrdinalIgnoreCase));
                if (name is null)
                {
                    return null;
                }
                path = Path.Combine(path, name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException)
        {
            return null;
        }
        return path.Length > 3 && SvoRayPaths.IsLocalPath(path) ? path : null;
    }
}
