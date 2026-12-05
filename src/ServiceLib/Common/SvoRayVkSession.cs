namespace ServiceLib.Common;

/// <summary>
/// The user's VK web session for FreeTurn. Since free-turn-proxy 5.0 the client joins a VK call
/// from the user's own VK account: it needs the cookies a browser signed in to VK sends to
/// <c>login.vk.ru</c>. SvoRay gets them from its sign-in window (WebView2) and keeps them in one
/// file, <c>%LOCALAPPDATA%\SvoRay\freeturn\vk_session.json</c>, in the client's own format
/// (<c>{"cookies":"a=b; c=d","ua":"..."}</c>). The client is given only the path
/// (<c>-vk-cookies-file</c>), reads the file and writes the cookies VK rotates back into it, so
/// the session lives on between runs. The cookies never reach a command line or a log.
/// <para>
/// The folder is in the user's profile, where any program of the user can change it, while
/// SvoRay runs as administrator: a folder that is a junction or a link is not written through,
/// the file is replaced by a move (a link planted there is replaced, never followed), and what
/// SvoRay reads back is only checked, never used elsewhere.
/// </para>
/// </summary>
public sealed class SvoRayVkSession
{
    public const string FolderName = "freeturn";
    public const string FileName = "vk_session.json";

    /// <summary>A session file larger than this is not the client's.</summary>
    public const int MaxFileBytes = 64 * 1024;

    private const int _maxCookies = 200;
    private const int _maxNameLength = 128;
    private const int _maxValueLength = 4096;
    private const int _maxUserAgentLength = 512;
    private const string _tag = "SvoRayVkSession";

    /// <summary>The cookie VK sets once an account is signed in (and sets to DELETED on sign-out).</summary>
    public const string SignedInCookie = "remixsid";

    private static readonly Regex _cookieName = new("^[!#$%&'*+.^_`|~0-9A-Za-z-]+$", RegexOptions.CultureInvariant);
    private static readonly Lazy<SvoRayVkSession> _instance = new(() => new(Path.Combine(Utils.StartupPath(), FolderName)));

    /// <summary>The session of this SvoRay, in its data folder.</summary>
    public static SvoRayVkSession Instance => _instance.Value;

    private readonly Lock _lock = new();
    private TaskCompletionSource _changed = NewSignal();
    private int _generation;

    /// <param name="folder">The folder the session file is kept in; tests give a folder of their own.</param>
    public SvoRayVkSession(string folder)
    {
        Folder = folder;
        FilePath = Path.Combine(folder, FileName);
    }

    public string Folder { get; }

    /// <summary>The file the client is pointed at.</summary>
    public string FilePath { get; }

    /// <summary>Counts the saves and sign-outs, so a client can tell whether the session it ran with is still the one on disk.</summary>
    public int Generation
    {
        get
        {
            lock (_lock)
            {
                return _generation;
            }
        }
    }

    /// <summary>Raised after a sign-in was saved or the session was dropped.</summary>
    public event Action? Changed;

    /// <summary>Whether a session is saved: the file is there, is a plain file of a sane size and holds cookies.</summary>
    public bool Exists()
    {
        try
        {
            if (!SvoRayPaths.IsLocalPath(FilePath))
            {
                return false;
            }
            var info = new FileInfo(FilePath);
            if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length is 0 or > MaxFileBytes)
            {
                return false;
            }
            return ReadCookies(File.ReadAllText(FilePath, Encoding.UTF8)) is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Saves the cookies of a sign-in (as WebView2 sends them to <see cref="SvoRayVkLogin.CookieUrl"/>)
    /// with the browser's User-Agent. False when there is nothing usable to save or the file
    /// could not be written; nothing of the cookies goes into the log either way.
    /// </summary>
    public bool Save(IEnumerable<KeyValuePair<string, string>> cookies, string? userAgent)
    {
        var header = BuildCookieHeader(cookies);
        if (header is null)
        {
            Logging.SaveLog($"{_tag}: the VK sign-in gave no cookies to keep");
            return false;
        }
        var content = Serialize(header, userAgent);
        lock (_lock)
        {
            if (!WriteFile(content))
            {
                return false;
            }
        }
        Logging.SaveLog($"{_tag}: a VK sign-in was saved");
        Signal();
        return true;
    }

    /// <summary>
    /// Drops the saved session: on sign-out, or after VK turned it down. With
    /// <paramref name="ifGeneration"/> only when nobody signed in again since that generation
    /// (a client that failed with an old session must not delete a fresh one). True when the
    /// file is gone.
    /// </summary>
    public bool Forget(int? ifGeneration = null)
    {
        lock (_lock)
        {
            if (ifGeneration is { } generation && generation != _generation)
            {
                return false;
            }
            if (!SvoRayPaths.IsLocalPath(FilePath))
            {
                // Never saved there either (see WriteFile); nothing of SvoRay's to remove.
                return false;
            }
            try
            {
                // A link put in its place is deleted as a link; its target is left alone.
                File.Delete(FilePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Logging.SaveLog($"{_tag}: the VK session could not be removed ({ex.GetType().Name})");
                return false;
            }
        }
        Logging.SaveLog($"{_tag}: the VK session was dropped");
        Signal();
        return true;
    }

    /// <summary>
    /// Waits until the session is saved or dropped, at most <paramref name="timeout"/>: the
    /// waiting client then looks at <see cref="Exists"/> again.
    /// </summary>
    public async Task WaitForChangeAsync(TimeSpan timeout, CancellationToken token)
    {
        Task changed;
        lock (_lock)
        {
            changed = _changed.Task;
        }
        await Task.WhenAny(changed, Task.Delay(timeout, token)).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// The <c>Cookie</c> header the client sends to login.vk.ru: <c>name=value</c> pairs joined
    /// by <c>"; "</c>, the first of each name. Pairs that would break the header (a name that is
    /// not a token, a value with ';' or a control character, anything overlong) are left out;
    /// null when none is left.
    /// </summary>
    public static string? BuildCookieHeader(IEnumerable<KeyValuePair<string, string>>? cookies)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var parts = new List<string>();
        foreach (var (name, rawValue) in cookies ?? [])
        {
            var value = rawValue?.Trim() ?? string.Empty;
            if (name.IsNullOrEmpty() || name.Length > _maxNameLength || !_cookieName.IsMatch(name)
                || value.Length > _maxValueLength || value.Any(c => c == ';' || char.IsControl(c))
                || !seen.Add(name))
            {
                continue;
            }
            parts.Add($"{name}={value}");
            if (parts.Count >= _maxCookies)
            {
                break;
            }
        }
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>The file's content: the client's own JSON, without a BOM (the client would not read one).</summary>
    public static string Serialize(string cookieHeader, string? userAgent)
    {
        var json = new JsonObject { ["cookies"] = cookieHeader };
        var ua = userAgent?.Trim();
        if (ua.IsNotEmpty() && ua!.Length <= _maxUserAgentLength && !ua.Any(char.IsControl))
        {
            json["ua"] = ua;
        }
        return json.ToJsonString();
    }

    /// <summary>The cookie header in a session file's content; null when it holds none (or is not the client's JSON).</summary>
    public static string? ReadCookies(string? content)
    {
        try
        {
            if (JsonNode.Parse(content ?? string.Empty) is JsonObject json
                && json["cookies"] is JsonValue value && value.TryGetValue<string>(out var cookies))
            {
                var pairs = cookies.Split(';')
                    .Select(part => part.Split('=', 2))
                    .Where(pair => pair.Length == 2)
                    .Select(pair => KeyValuePair.Create(pair[0].Trim(), pair[1]));
                return BuildCookieHeader(pairs);
            }
        }
        catch (JsonException)
        {
        }
        return null;
    }

    /// <summary>Whether cookies (as WebView2 gives them for VK) are those of a signed-in account.</summary>
    public static bool LooksSignedIn(IEnumerable<KeyValuePair<string, string>>? cookies)
    {
        return (cookies ?? []).Any(c => c.Key == SignedInCookie
                                        && c.Value.IsNotEmpty()
                                        && !c.Value.Equals("DELETED", StringComparison.OrdinalIgnoreCase));
    }

    private bool WriteFile(string content)
    {
        string? temp = null;
        try
        {
            if (!SvoRayPaths.IsLocalPath(Folder) || !SvoRayPaths.IsLocalPath(FilePath))
            {
                Logging.SaveLog($"{_tag}: the data folder is not on a local drive; the VK session is not saved");
                return false;
            }
            Directory.CreateDirectory(Folder);
            if (SvoRayFileSystem.IsReparsePoint(Folder))
            {
                Logging.SaveLog($"{_tag}: the session folder is a link; the VK session is not saved");
                return false;
            }
            temp = Path.Combine(Folder, $"{FileName}.{Guid.NewGuid():N}.tmp");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = new UTF8Encoding(false).GetBytes(content);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            // Replaces the entry itself: a link someone put at the file's place is not followed.
            File.Move(temp, FilePath, overwrite: true);
            temp = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Logging.SaveLog($"{_tag}: the VK session could not be saved ({ex.GetType().Name})");
            return false;
        }
        finally
        {
            if (temp is not null)
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private void Signal()
    {
        TaskCompletionSource previous;
        lock (_lock)
        {
            _generation++;
            previous = _changed;
            _changed = NewSignal();
        }
        previous.TrySetResult();
        Changed?.Invoke();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
