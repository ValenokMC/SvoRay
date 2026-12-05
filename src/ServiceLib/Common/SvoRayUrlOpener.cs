namespace ServiceLib.Common;

/// <summary>
/// Opens a web page for the user, the one way every link, button and menu item of SvoRay uses.
/// SvoRay runs as administrator; a link opened through the shell from it would start the browser
/// with those rights. Instead Explorer is started (not through the shell) with the address as
/// its only argument: the running Explorer opens it in the default browser with the user's own
/// rights. Only absolute http and https addresses are opened (and tg:// for a provider's support
/// link, see <see cref="OpenSupport"/>).
/// </summary>
public static class SvoRayUrlOpener
{
    public const int MaxLength = 2048;
    private const string _tag = "SvoRayUrlOpener";

    /// <summary>Where Explorer is when Windows is on the C: drive; the fallback of <see cref="ExplorerPath"/>.</summary>
    public const string FallbackExplorerPath = @"C:\Windows\explorer.exe";

    /// <summary>
    /// Explorer in the real Windows folder, as Windows itself reports it (Windows may be on
    /// another drive), checked to be a local path with the file there; otherwise the fixed C:
    /// path. Never taken from an environment variable or a setting, so nothing can redirect it.
    /// </summary>
    public static readonly string ExplorerPath = ResolveExplorerPath(
        OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.Windows) : null);

    /// <summary>
    /// <c>X:\Windows\explorer.exe</c> for the drive letter X whose <c>Windows</c> folder is
    /// <paramref name="windowsDirectory"/>, when <paramref name="fileExists"/> finds it there;
    /// otherwise <see cref="FallbackExplorerPath"/>. The result is built from a drive letter and
    /// constants, never from the reported text itself, so only that one shape can be returned.
    /// </summary>
    public static string ResolveExplorerPath(string? windowsDirectory, Func<string, bool> fileExists)
    {
        if (SvoRayPaths.IsLocalPath(windowsDirectory))
        {
            var reported = windowsDirectory!.TrimEnd('\\', '/');
            for (var letter = 'A'; letter <= 'Z'; letter++)
            {
                if (string.Equals(reported, $@"{letter}:\Windows", StringComparison.OrdinalIgnoreCase))
                {
                    var candidate = $@"{letter}:\Windows\explorer.exe";
                    return fileExists(candidate) ? candidate : FallbackExplorerPath;
                }
            }
        }
        return FallbackExplorerPath;
    }

    private static string ResolveExplorerPath(string? windowsDirectory) =>
        ResolveExplorerPath(windowsDirectory, File.Exists);

    /// <summary>Whether a page can be opened here at all: Explorer is where Windows keeps it.</summary>
    public static bool CanOpen => OperatingSystem.IsWindows() && File.Exists(ExplorerPath);

    /// <summary>
    /// The address as it is handed to Explorer, or null when <paramref name="url"/> is not an
    /// absolute http or https address with a host (with <paramref name="allowTelegram"/>, a
    /// <c>tg://</c> link too). Spaces and quotes are escaped, and commas, which Explorer reads as
    /// separators of its own options.
    /// </summary>
    public static string? Normalize(string? url, bool allowTelegram = false)
    {
        var value = url?.Trim();
        if (value.IsNullOrEmpty() || value!.Length > MaxLength
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Host.IsNullOrEmpty())
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        {
            return uri.AbsoluteUri.Replace(",", "%2C");
        }

        // A Telegram link keeps its own form (tg://resolve?domain=...), so it is only checked.
        if (allowTelegram
            && uri.Scheme.Equals("tg", StringComparison.OrdinalIgnoreCase)
            && value.StartsWith("tg://", StringComparison.OrdinalIgnoreCase)
            && !value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or ','))
        {
            return value;
        }
        return null;
    }

    /// <summary>
    /// How <paramref name="url"/> is opened: Explorer with the checked address as its single
    /// argument, not through the shell, and without the variables SvoRay does not pass on.
    /// Null when the address is refused.
    /// </summary>
    public static ProcessStartInfo? BuildStartInfo(string? url, bool allowTelegram = false)
    {
        var target = Normalize(url, allowTelegram);
        if (target is null)
        {
            return null;
        }

        var info = new ProcessStartInfo(ExplorerPath)
        {
            UseShellExecute = false,
        };
        info.ArgumentList.Add(target);
        SvoRayProcessEnvironment.Scrub(info);
        return info;
    }

    /// <summary>Opens <paramref name="url"/> in the user's browser; false when it was refused or could not be opened.</summary>
    public static bool Open(string? url)
    {
        return Start(BuildStartInfo(url));
    }

    /// <summary>
    /// Opens a provider's support link from a subscription (checked by <see cref="SvoRaySupportUrl"/>,
    /// SvoRay's own issues page otherwise). Such a link may also be a tg:// one.
    /// </summary>
    public static bool OpenSupport(string? candidate)
    {
        return Start(BuildStartInfo(SvoRaySupportUrl.Resolve(candidate), allowTelegram: true));
    }

    private static bool Start(ProcessStartInfo? info)
    {
        if (info is null)
        {
            // Not the address: it may come from a subscription.
            Logging.SaveLog($"{_tag}: a link that is not a web address was not opened");
            return false;
        }
        if (!CanOpen)
        {
            Logging.SaveLog($"{_tag}: Explorer was not found; the link was not opened");
            return false;
        }
        try
        {
            using var process = Process.Start(info);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Logging.SaveLog($"{_tag}: {ex.GetType().Name}");
            return false;
        }
    }
}
