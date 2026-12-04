namespace ServiceLib.Common;

/// <summary>
/// Checks for paths SvoRay reads from data it does not control: launcher records, the registry,
/// a folder the user picked, its own data folder.
/// </summary>
/// <remarks>
/// SvoRay runs elevated, and some launcher records live in folders any user can write to
/// (ProgramData). A planted <c>\\host\share</c> path would make it open a network share, and
/// Windows would hand that host the user's NTLM credentials. Only fully qualified paths on a
/// local drive are touched.
/// </remarks>
public static class SvoRayPaths
{
    /// <summary>
    /// True for a fully qualified path on a local fixed, removable or RAM drive, such as
    /// <c>C:\Games</c> or <c>E:/SteamLibrary</c>. False for shares (<c>\\host\share</c>), device
    /// paths (<c>\\?\</c>, <c>\\.\</c>), relative paths, mapped network drives and anything
    /// malformed.
    /// </summary>
    public static bool IsLocalPath(string? path)
    {
        if (path is null || path.Length < 3 || path.Length > 32767)
        {
            return false;
        }
        if (!char.IsAsciiLetter(path[0]) || path[1] != ':' || (path[2] != '\\' && path[2] != '/'))
        {
            return false;
        }
        if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return false;
        }

        try
        {
            if (!Path.IsPathFullyQualified(path))
            {
                return false;
            }
            var drive = new DriveInfo(path[..1]);
            return drive.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The file a custom outbound (<see cref="EConfigType.Outbound"/>) names in its address; see
    /// <see cref="ResolveCustomServerFile"/>.
    /// </summary>
    public static string? ResolveCustomOutboundFile(string? address) => ResolveCustomServerFile(address);

    /// <summary>
    /// The file a custom config (<see cref="EConfigType.Custom"/>) or a custom outbound
    /// (<see cref="EConfigType.Outbound"/>) names in its address: the name as given (relative to
    /// the working folder), else under the config folder, as upstream looks it up. Null unless
    /// that is an existing file on a local drive. The address can be edited by hand or come back
    /// with a restored backup, so a share or device path is refused before anything touches it -
    /// even File.Exists would open the share.
    /// </summary>
    public static string? ResolveCustomServerFile(string? address)
    {
        if (address.IsNullOrEmpty())
        {
            return null;
        }
        foreach (var candidate in new[] { address!, Utils.GetConfigPath(address!) })
        {
            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(candidate);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }
            if (IsLocalPath(fullPath) && File.Exists(fullPath))
            {
                return fullPath;
            }
        }
        return null;
    }

    /// <summary>
    /// True for a name that stays a single file inside the folder it is combined with: no
    /// separators of either kind, no "..", nothing Windows forbids in a file name. Rule-set names
    /// come from routing rules, which a subscription's routing profile feeds.
    /// </summary>
    public static bool IsPlainFileName(string? name)
    {
        return !name.IsNullOrEmpty()
               && !name!.Contains("..", StringComparison.Ordinal)
               && name.IndexOfAny(['\\', '/', ':']) < 0
               && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    /// <summary>
    /// The copy of a custom server's config that v2rayN keeps in the config folder, which it
    /// deletes with the server: only for an address that is a plain file name, as v2rayN itself
    /// stores it (a GUID and the extension of the imported file). Null for anything else. The
    /// address comes from the database, which a restored backup or any program of the user can
    /// change, and SvoRay runs elevated: an address like <c>C:\Windows\...</c> must not make it
    /// delete or open a file outside that folder.
    /// </summary>
    public static string? OwnConfigFile(string? address)
    {
        return IsPlainFileName(address) ? Utils.GetConfigPath(address!) : null;
    }

    /// <summary>Deletes <see cref="OwnConfigFile"/> of <paramref name="address"/>, if it names one.</summary>
    public static void DeleteOwnConfigFile(string? address)
    {
        if (!IsPlainFileName(address))
        {
            return;
        }
        // GetFileName keeps only the last segment: the file stays inside the config folder.
        File.Delete(Utils.GetConfigPath(Path.GetFileName(address!)));
    }

    private static readonly HashSet<string> ConfigFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".jsonc", ".yaml", ".yml", ".txt", ".conf"
    };

    /// <summary>
    /// How "Edit" opens a custom server's config file: a config file (.json, .yaml and the like)
    /// with the program Windows opens it with, anything else in Notepad. The shell would run an
    /// .exe or a script it is handed, with SvoRay's administrator rights.
    /// </summary>
    public static (string FileName, string Arguments) OpenConfigFileCommand(string file)
    {
        return ConfigFileExtensions.Contains(Path.GetExtension(file))
            ? (file, string.Empty)
            : (Path.Combine(Environment.SystemDirectory, "notepad.exe"), file);
    }

    /// <summary>
    /// The font files of v2rayN's font folder (guiFonts in the data folder) for the font list:
    /// the .ttf and .ttc files directly in it. SvoRay runs elevated and the data folder is one any
    /// program of the user can write to, so only a folder on a local drive inside
    /// <paramref name="ownFolder"/> (SvoRay's own folder) is read, and only plain file names that
    /// stay inside it come back, as full paths.
    /// </summary>
    public static IReadOnlyList<string> FontFiles(string? folder, string? ownFolder)
    {
        if (!IsLocalPath(folder) || !IsLocalPath(ownFolder))
        {
            return [];
        }

        string root;
        string own;
        try
        {
            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder!));
            own = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ownFolder!)) + Path.DirectorySeparatorChar;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return [];
        }
        if (!root.StartsWith(own, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(root))
        {
            return [];
        }

        var inside = root + Path.DirectorySeparatorChar;
        var files = new List<string>();
        try
        {
            foreach (var found in Directory.EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(found);
                var extension = Path.GetExtension(name);
                if (!IsPlainFileName(name)
                    || !(extension.Equals(".ttf", StringComparison.OrdinalIgnoreCase)
                         || extension.Equals(".ttc", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                var file = Path.GetFullPath(Path.Combine(root, name));
                if (file.StartsWith(inside, StringComparison.OrdinalIgnoreCase))
                {
                    files.Add(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return files;
        }
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }
}
