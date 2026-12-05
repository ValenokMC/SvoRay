namespace ServiceLib.Common;

/// <summary>
/// What SvoRay's log keeps of a path or an error. The log is a plain file users attach to bug
/// reports and copy from the Log page, so:
/// <list type="bullet">
/// <item>the user's own folders become <c>%LOCALAPPDATA%</c> and <c>%USERPROFILE%</c>, as their
/// paths carry the account name (<see cref="Paths(string?)"/>, applied to every line of the log
/// file by <see cref="Logging"/>);</item>
/// <item>an error on the subscription path keeps its type and a message without addresses
/// (<see cref="Describe"/>): the network's errors name the host they could not reach, and that
/// is the subscription's.</item>
/// </list>
/// </summary>
public static class SvoRayLogRedact
{
    public const string LocalAppDataName = "%LOCALAPPDATA%";
    public const string UserProfileName = "%USERPROFILE%";

    /// <summary>At most this many exceptions of a chain are described.</summary>
    private const int MaxChain = 4;

    private static readonly Lazy<Func<string, string>> _ownFolders = new(() => FolderReplacer(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));

    private static readonly Regex _url = new(@"\b[A-Za-z][A-Za-z0-9+.\-]*://[^\s""'<>]+", RegexOptions.CultureInvariant);

    private static readonly Regex _v6 = new(@"\[[0-9A-Fa-f:.%a-zA-Z]*:[0-9A-Fa-f:.%a-zA-Z]*\](?::\d{1,5})?", RegexOptions.CultureInvariant);

    private static readonly Regex _v4 = new(@"(?<![\w.])\d{1,3}(?:\.\d{1,3}){3}(?::\d{1,5})?(?![\w.])", RegexOptions.CultureInvariant);

    // A name with a dot and a letter top-level label, not part of a path or a longer word.
    private static readonly Regex _host = new(
        @"(?<![\w.\\/%\-])(?:[A-Za-z0-9](?:[A-Za-z0-9\-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z][A-Za-z0-9\-]{0,61}[A-Za-z0-9](?::\d{1,5})?(?![\w\-\\/])",
        RegexOptions.CultureInvariant);

    /// <summary><paramref name="text"/> with this account's local app data and profile folders as variables.</summary>
    public static string Paths(string? text)
    {
        return text.IsNullOrEmpty() ? text ?? string.Empty : _ownFolders.Value(text!);
    }

    /// <summary><see cref="Paths(string?)"/> for the given folders; for tests.</summary>
    internal static string Paths(string? text, string? localAppData, string? userProfile)
    {
        return text.IsNullOrEmpty() ? text ?? string.Empty : FolderReplacer(localAppData, userProfile)(text!);
    }

    /// <summary>
    /// A message with every address taken out: URLs, IP addresses and host names (with their
    /// ports) become <c>&lt;url&gt;</c>, <c>&lt;address&gt;</c> and <c>&lt;host&gt;</c>.
    /// </summary>
    public static string Message(string? text)
    {
        if (text.IsNullOrEmpty())
        {
            return string.Empty;
        }
        var result = _url.Replace(text!, "<url>");
        result = _v6.Replace(result, "<address>");
        result = _v4.Replace(result, "<address>");
        return _host.Replace(result, "<host>");
    }

    /// <summary>
    /// An exception for the log: the type and the redacted message of it and of up to
    /// <paramref name="depth"/> - 1 of its inner exceptions, joined by <c> -&gt; </c>.
    /// </summary>
    public static string Describe(Exception? ex, int depth = MaxChain)
    {
        var parts = new List<string>();
        for (var current = ex; current is not null && parts.Count < depth; current = current.InnerException)
        {
            var message = Message(Paths(current.Message));
            parts.Add(message.IsNullOrEmpty() ? current.GetType().Name : $"{current.GetType().Name}: {message}");
        }
        return string.Join(" -> ", parts);
    }

    private static Func<string, string> FolderReplacer(string? localAppData, string? userProfile)
    {
        // The longer folder first: the local app data folder lies inside the profile.
        var folders = new[] { (Folder: localAppData, Name: LocalAppDataName), (Folder: userProfile, Name: UserProfileName) }
            .Select(f => (Folder: Normalize(f.Folder), f.Name))
            .Where(f => f.Folder is not null)
            .Select(f => (Pattern: FolderPattern(f.Folder!), f.Name))
            .ToList();
        return text =>
        {
            foreach (var (pattern, name) in folders)
            {
                text = pattern.Replace(text, name);
            }
            return text;
        };
    }

    /// <summary>A folder worth replacing: rooted, below the drive's root, without the trailing separator.</summary>
    private static string? Normalize(string? folder)
    {
        if (folder.IsNullOrEmpty())
        {
            return null;
        }
        var trimmed = folder!.TrimEnd('\\', '/');
        return trimmed.Length >= 4 && Path.IsPathRooted(trimmed) ? trimmed : null;
    }

    /// <summary>The folder with either separator, in any case, and only where the folder's name ends.</summary>
    private static Regex FolderPattern(string folder)
    {
        var parts = folder.Split('\\', '/').Select(Regex.Escape);
        return new Regex(string.Join(@"[\\/]", parts) + @"(?![^\\/\s""'<>:;,)\]])",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    }
}
