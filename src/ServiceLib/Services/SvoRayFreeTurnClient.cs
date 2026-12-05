namespace ServiceLib.Services;

public enum ESvoRayFreeTurnState
{
    /// <summary>The client is starting or getting the relay credentials.</summary>
    Starting,

    /// <summary>
    /// The connection needs the user's VK account and no session is saved (or VK turned the saved
    /// one down): the client waits, not started, until the user signs in to VK.
    /// </summary>
    WaitingForVkLogin,

    /// <summary>At least one stream reached the server through the relay.</summary>
    Connected,

    /// <summary>The client stopped; it is started again after a pause.</summary>
    Restarting,

    /// <summary>The client failed too often in a row; it goes on trying, but only every few minutes.</summary>
    Failed,
}

/// <summary>What the client's errors point at, as far as its log tells.</summary>
public enum ESvoRayFreeTurnProblem
{
    Unknown,

    /// <summary>The VK call link is invalid, expired or the call is over: only a new link helps.</summary>
    LinkInvalid,

    /// <summary>The network, VK or the relay did not answer: waiting may help.</summary>
    Network,

    /// <summary>VK turned the saved web session down (or there was none): only a new sign-in helps.</summary>
    VkSession,
}

/// <summary>What one FreeTurn client is doing, for the FreeTurn panel.</summary>
public sealed record SvoRayFreeTurnStatus
{
    /// <summary>The connection it serves (<see cref="SvoRayFreeTurnManager.KeyOf"/>), the same across subscription refreshes.</summary>
    public required string Key { get; init; }
    public string Remarks { get; init; } = string.Empty;
    public ESvoRayFreeTurnState State { get; init; } = ESvoRayFreeTurnState.Starting;

    /// <summary>The last error the client reported, without its log prefix.</summary>
    public string? LastError { get; init; }

    /// <summary>What <see cref="LastError"/> points at; cleared once the relay is up.</summary>
    public ESvoRayFreeTurnProblem Problem { get; init; } = ESvoRayFreeTurnProblem.Unknown;
}

/// <summary>A running FreeTurn client, as <see cref="SvoRayFreeTurnManager"/> sees it.</summary>
public interface ISvoRayFreeTurnClient : IDisposable
{
    /// <summary>The loopback UDP port the core sends its WireGuard packets to.</summary>
    int ListenPort { get; }

    SvoRayFreeTurnStatus Status { get; }

    /// <summary>Raised from a background thread whenever <see cref="Status"/> changes.</summary>
    event Action? StatusChanged;
}

/// <summary>Everything needed to start one FreeTurn client.</summary>
/// <param name="Secrets">Values masked in the client's log before SvoRay keeps or shows it: the call link, the key, the Client ID.</param>
/// <param name="VkSession">
/// The VK web session the client's arguments point at, for a connection through a VK call; null
/// for one that needs none (a WorkSpace guest link, the direct provider). Without a saved session
/// the client is not started but waits for the sign-in.
/// </param>
public sealed record SvoRayFreeTurnClientSettings(
    string Key,
    string Remarks,
    string ExePath,
    Func<int, IReadOnlyList<string>> BuildArguments,
    IReadOnlyList<string>? Secrets = null,
    SvoRayVkSession? VkSession = null);

/// <summary>
/// Runs the FreeTurn client (free-turn-proxy's <c>client.exe</c>) as a hidden child process: it
/// listens on a loopback UDP port and carries what arrives there to the FreeTurn server through
/// the TURN relay of a VK call. The port is picked once and kept, because the core config points
/// at it; when the client exits it is started again after a growing pause. After
/// <see cref="MaxFailures"/> short runs in a row the state turns to <see cref="ESvoRayFreeTurnState.Failed"/>
/// (with a notice) and the pauses become minutes, longest when the link is invalid (an ended call
/// or a revoked Client ID would otherwise mean VK logins all day).
/// <para>
/// A VK call is joined from the user's VK account (free-turn-proxy 5): without a saved session
/// (<see cref="SvoRayVkSession"/>) the client is not started, the state is
/// <see cref="ESvoRayFreeTurnState.WaitingForVkLogin"/>, and it starts as soon as the user has
/// signed in. When VK turns the session down, the client says so and exits; the session is
/// dropped and the client waits for a new sign-in instead of asking VK again and again.
/// </para>
/// <para>
/// On Windows the client runs without SvoRay's administrator rights
/// (<see cref="SvoRayLimitedProcess"/>), so its state lands in the user's own profile and not in
/// the program folder. It never opens a browser itself: its PATH holds only its own folder, where
/// neither rundll32 nor cmd is found. The process sits in a job object, so it ends with SvoRay
/// even when SvoRay is killed.
/// </para>
/// </summary>
public sealed class SvoRayFreeTurnClient : ISvoRayFreeTurnClient
{
    private const string _tag = "SvoRayFreeTurnClient";

    /// <summary>Short runs in a row before the state turns to Failed and the pauses become long.</summary>
    public const int MaxFailures = 6;

    /// <summary>Pauses before each restart; a client that ran for a while starts from the first again.</summary>
    private static readonly TimeSpan[] _restartDelays =
    [
        TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60),
    ];

    private static readonly TimeSpan[] _failedDelays =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10),
    ];

    private static readonly TimeSpan _healthyRun = TimeSpan.FromMinutes(1);

    /// <summary>How often a client that waits for the VK sign-in looks at the session file again, besides being told.</summary>
    private static readonly TimeSpan _sessionPoll = TimeSpan.FromSeconds(15);

    private static readonly Lock _jobLock = new();
    private static WindowsJobService? _job;

    private readonly SvoRayFreeTurnClientSettings _settings;
    private readonly CancellationTokenSource _cts = new();
    private readonly Lock _lock = new();
    private Process? _process;
    private SvoRayFreeTurnStatus _status;

    public int ListenPort { get; }

    public SvoRayFreeTurnStatus Status
    {
        get
        {
            lock (_lock)
            {
                return _status;
            }
        }
    }

    public event Action? StatusChanged;

    public SvoRayFreeTurnClient(SvoRayFreeTurnClientSettings settings)
    {
        _settings = settings;
        _status = new SvoRayFreeTurnStatus { Key = settings.Key, Remarks = settings.Remarks };
        ListenPort = FindFreeUdpPort();
        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    /// <summary>
    /// The status after one line of the client's log. The client logs with Go's standard logger
    /// ("date time [LEVEL] text"); only the lines that change what the user should do are read.
    /// The client's terminal errors are joined Go errors, so what they are about (VK_SESSION_EXPIRED,
    /// INVALID_JOIN_LINK, "VK WorkSpace: ...") comes on a line of its own, without the date: such
    /// a line after an error belongs to that error.
    /// </summary>
    public static SvoRayFreeTurnStatus ReadLogLine(SvoRayFreeTurnStatus status, string? line)
    {
        if (line.IsNullOrEmpty())
        {
            return status;
        }

        if (line!.Contains("TURN allocation up", StringComparison.Ordinal))
        {
            return status with { State = ESvoRayFreeTurnState.Connected, LastError = null, Problem = ESvoRayFreeTurnProblem.Unknown };
        }

        var error = line.IndexOf("[ERROR]", StringComparison.Ordinal);
        if (error >= 0)
        {
            var text = line[(error + "[ERROR]".Length)..].Trim();
            return status with
            {
                LastError = Shorten(text),
                Problem = ClassifyError(text, status.Problem),
            };
        }
        if (status.LastError is not null && !_goStamp.IsMatch(line))
        {
            return status with
            {
                LastError = Shorten($"{status.LastError} {line.Trim()}"),
                Problem = ClassifyError(line, status.Problem),
            };
        }
        // The session's own markers count wherever they are, a [WARN] line included.
        if (IsSessionProblem(line))
        {
            return status with { Problem = ESvoRayFreeTurnProblem.VkSession };
        }
        return status;
    }

    private static string Shorten(string text) => text.Length > 300 ? text[..300] : text;

    /// <summary>
    /// What says the VK web session is missing or turned down, in free-turn-proxy 5.1: its error
    /// codes, the sentence it exits with, and its complaints about the session file.
    /// </summary>
    private static readonly string[] _sessionMarkers =
    [
        "VK_SESSION_EXPIRED", "VK_SESSION_REQUIRED", "VK_AUTH_CANCELLED",
        "VK session rejected", "vk session file", "vk: empty or invalid cookies",
        "сессия VK истекла", "сессия VK не найдена",
    ];

    private static bool IsSessionProblem(string text)
        => _sessionMarkers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] _linkMarkers =
    [
        "INVALID_JOIN_LINK", "CALL_FULL", "invalid guest", "guest invitation rejected", "call grant rejected",
        "call is over", "call has ended", "call ended", "call not found", "conference not found",
        "invalid call", "invalid link", "link expired", "link is expired", "expired",
        "forbidden", "unauthorized", "access denied", "client id", "not allowed",
    ];

    private static readonly string[] _networkMarkers =
    [
        "timeout", "timed out", "no such host", "connection refused", "connection reset", "network is unreachable",
        "unreachable", "i/o", "dial", "eof", "broken pipe", "tls", "lookup", "rate limit",
    ];

    /// <summary>
    /// What an [ERROR] line of the client points at. The VK session outranks the rest (the client
    /// cannot go on without a new sign-in), a link problem outranks a network one (it is the one
    /// the user can fix), and an earlier verdict is kept when a line says nothing.
    /// </summary>
    public static ESvoRayFreeTurnProblem ClassifyError(string text, ESvoRayFreeTurnProblem previous)
    {
        if (IsSessionProblem(text))
        {
            return ESvoRayFreeTurnProblem.VkSession;
        }
        if (_linkMarkers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            return previous == ESvoRayFreeTurnProblem.VkSession ? previous : ESvoRayFreeTurnProblem.LinkInvalid;
        }
        if (previous is not ESvoRayFreeTurnProblem.LinkInvalid and not ESvoRayFreeTurnProblem.VkSession
            && _networkMarkers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            return ESvoRayFreeTurnProblem.Network;
        }
        return previous;
    }

    /// <summary>The prefix the Log page knows FreeTurn lines by.</summary>
    public const string LogPrefix = SvoRayLogLine.FreeTurnPrefix;

    private static readonly Regex _goStamp = new(@"^\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}(?:\.\d+)? ", RegexOptions.CultureInvariant);

    /// <summary>
    /// A client log line as SvoRay keeps and shows it: masked, with the client's own timestamp
    /// first (so the Log page reads its time) and <see cref="LogPrefix"/> after it.
    /// </summary>
    public static string FormatLogLine(string line, IReadOnlyList<string>? secrets)
    {
        var masked = MaskLogLine(line, secrets);
        var stamp = _goStamp.Match(masked);
        return stamp.Success
            ? stamp.Value + LogPrefix + masked[stamp.Length..]
            : LogPrefix + masked;
    }

    private static readonly Regex _longHex = new(@"\b[0-9a-fA-F]{24,}\b", RegexOptions.CultureInvariant);
    private static readonly Regex _query = new(@"(https?://[^\s?#]+)[?#]\S*", RegexOptions.CultureInvariant);
    private static readonly Regex _callLink = new(@"https?://[^\s]*/call/[^\s]*", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex _namedSecret = new(
        @"\b(token|access_token|session_token|secret|password|pass|key|obf-key|cid|client[ _-]?id)(\s*[=:]\s*)\S+",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>
    /// A log line of the client with what must not land in a log file hidden: the known secrets
    /// of this connection, any call link, query strings (session tokens ride in them), named
    /// secrets and long hex strings such as keys and Client IDs.
    /// </summary>
    public static string MaskLogLine(string line, IReadOnlyList<string>? secrets)
    {
        var masked = line;
        foreach (var secret in secrets ?? [])
        {
            if (secret.IsNotEmpty() && secret.Length >= 4)
            {
                masked = masked.Replace(secret, "<hidden>", StringComparison.OrdinalIgnoreCase);
            }
        }
        masked = _callLink.Replace(masked, "<call link>");
        masked = _query.Replace(masked, "$1?<hidden>");
        masked = _namedSecret.Replace(masked, "$1$2<hidden>");
        return _longHex.Replace(masked, "<hidden>");
    }

    /// <summary>The sentence for a Failed client: a bad link, a bad network and a dropped VK session need different things from the user.</summary>
    public static string DescribeFailure(ESvoRayFreeTurnProblem problem)
    {
        return problem switch
        {
            ESvoRayFreeTurnProblem.LinkInvalid => ResUI.SvoRayFreeTurnStateFailedLink,
            ESvoRayFreeTurnProblem.Network => ResUI.SvoRayFreeTurnStateFailedNetwork,
            ESvoRayFreeTurnProblem.VkSession => ResUI.SvoRayFreeTurnStateVkLogin,
            _ => ResUI.SvoRayFreeTurnStateFailed,
        };
    }

    /// <summary>
    /// The variables free-turn-proxy reads a VK session from. SvoRay hands the client its session
    /// as a file of its own; one the user's environment happens to carry is not passed on.
    /// </summary>
    public static IReadOnlyList<string> VkSessionVariables { get; } = ["VK_COOKIES", "VK_USER_AGENT"];

    /// <summary>
    /// The client's environment: SvoRay's own, with PATH cut down to the client's folder, so the
    /// client finds no program to open a browser with, and without the variables SvoRay does not
    /// pass on (<see cref="SvoRayProcessEnvironment"/>, <see cref="VkSessionVariables"/>).
    /// </summary>
    public static Dictionary<string, string> BuildEnvironment(System.Collections.IDictionary current, string exeFolder)
    {
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in current)
        {
            if (entry.Key is string name && entry.Value is string value && !SvoRayProcessEnvironment.IsUnsafe(name)
                && !VkSessionVariables.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                environment[name] = value;
            }
        }
        environment["PATH"] = exeFolder;
        return environment;
    }

    /// <summary>
    /// The pause before restart number <paramref name="failures"/>: seconds at first, then (from
    /// <see cref="MaxFailures"/> on) 1, 2, 5 and 10 minutes; always 10 when the link is invalid.
    /// </summary>
    public static TimeSpan RestartDelay(int failures, ESvoRayFreeTurnProblem problem = ESvoRayFreeTurnProblem.Unknown)
    {
        if (failures < MaxFailures)
        {
            return _restartDelays[Math.Min(failures, _restartDelays.Length - 1)];
        }
        return problem == ESvoRayFreeTurnProblem.LinkInvalid
            ? _failedDelays[^1]
            : _failedDelays[Math.Min(failures - MaxFailures, _failedDelays.Length - 1)];
    }

    /// <summary>
    /// Whether a client drops its VK session after its process ended, given the problem its log
    /// showed: a session VK turned down is of no use, and the client waits for a new sign-in
    /// instead of starting again after <see cref="RestartDelay"/>.
    /// </summary>
    public static bool ShouldDropSession(ESvoRayFreeTurnProblem problem, bool usesVkSession)
        => usesVkSession && problem == ESvoRayFreeTurnProblem.VkSession;

    private async Task RunAsync(CancellationToken token)
    {
        var failures = 0;
        while (!token.IsCancellationRequested)
        {
            var session = _settings.VkSession;
            if (session is not null && !session.Exists())
            {
                // Nothing to join the call with: no VK login is tried until the user has signed in.
                Update(s => s with { State = ESvoRayFreeTurnState.WaitingForVkLogin });
                try
                {
                    await session.WaitForChangeAsync(_sessionPoll, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                failures = 0;
                continue;
            }

            var generation = session?.Generation ?? 0;
            var started = DateTime.UtcNow;
            try
            {
                await RunOnceAsync(token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (LimitedStartException ex)
            {
                // It is never started with SvoRay's own rights instead: its state would land in the
                // program folder and be read back by every later run.
                Logging.SaveLog($"{_tag}: could not start the FreeTurn client without administrator rights: {ex.Message}");
                Update(s => s with { State = ESvoRayFreeTurnState.Failed, LastError = ex.Message });
                return;
            }
            catch (Exception ex)
            {
                Logging.SaveLog(_tag, ex);
                Update(s => s with { LastError = ex.Message });
            }
            if (token.IsCancellationRequested)
            {
                break;
            }

            // Dropped only if nobody signed in again meanwhile; if it cannot be dropped, the
            // pauses below keep the client from asking VK in a loop.
            if (session is not null && ShouldDropSession(Status.Problem, usesVkSession: true) && session.Forget(generation))
            {
                Logging.SaveLog($"{_tag}: VK turned down the session of {_settings.Remarks}; FreeTurn waits for a new VK sign-in");
                failures = 0;
                continue;
            }

            failures = DateTime.UtcNow - started >= _healthyRun ? 0 : failures + 1;
            var delay = RestartDelay(failures, Status.Problem);
            if (failures >= MaxFailures)
            {
                Update(s => s with { State = ESvoRayFreeTurnState.Failed });
                if (failures == MaxFailures)
                {
                    Logging.SaveLog($"{_tag}: the FreeTurn client for {_settings.Remarks} failed {failures} times in a row; trying again every {delay.TotalMinutes:0} min or so");
                    var text = DescribeFailure(Status.Problem);
                    NoticeManager.Instance.Enqueue(text);
                    AppEvents.TrayNoticeRequested.Publish((ResUI.SvoRayFreeTurnFailedTitle, text));
                }
            }
            else
            {
                Update(s => s with { State = ESvoRayFreeTurnState.Restarting });
            }
            try
            {
                await Task.Delay(delay, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken token)
    {
        var arguments = _settings.BuildArguments(ListenPort);
        var folder = Path.GetDirectoryName(_settings.ExePath) ?? string.Empty;
        var environment = BuildEnvironment(Environment.GetEnvironmentVariables(), folder);

        // A session problem belongs to the session it was seen with; this run may have a new one.
        Update(s => s with
        {
            State = ESvoRayFreeTurnState.Starting,
            Problem = s.Problem == ESvoRayFreeTurnProblem.VkSession ? ESvoRayFreeTurnProblem.Unknown : s.Problem,
        });
        if (OperatingSystem.IsWindows())
        {
            await RunLimitedAsync(arguments, folder, environment, token);
        }
        else
        {
            await RunPlainAsync(arguments, folder, environment, token);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private async Task RunLimitedAsync(IReadOnlyList<string> arguments, string folder, Dictionary<string, string> environment,
        CancellationToken token)
    {
        SvoRayLimitedProcess limited;
        Task readers;
        lock (_lock)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                limited = SvoRayLimitedProcess.Start(_settings.ExePath, arguments, folder, environment);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or IOException)
            {
                throw new LimitedStartException(ex.Message, ex);
            }
            try
            {
                // Into the job before it runs a single instruction, so it never outlives SvoRay.
                if (!AddToJob(limited.Handle))
                {
                    throw new LimitedStartException("the client could not be tied to SvoRay's job", null);
                }
                limited.Resume();
                readers = Task.WhenAll(ReadLinesAsync(limited.Output), ReadLinesAsync(limited.Error));
                _process = limited.Process;
            }
            catch
            {
                limited.Terminate();
                limited.Dispose();
                throw;
            }
        }

        try
        {
            await limited.Process.WaitForExitAsync(token);
            await WaitForReadersAsync(readers);
            Logging.SaveLog($"{_tag}: the FreeTurn client for {_settings.Remarks} exited with code {limited.Process.ExitCode}");
        }
        finally
        {
            lock (_lock)
            {
                _process = null;
            }
            limited.Terminate();
            // Closing the pipes ends their reads even if another process still holds a writing end.
            limited.Dispose();
        }
    }

    private async Task RunPlainAsync(IReadOnlyList<string> arguments, string folder, Dictionary<string, string> environment,
        CancellationToken token)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _settings.ExePath,
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // One argument each, never a joined string: a value from the link cannot split into more.
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        startInfo.Environment.Clear();
        foreach (var (name, value) in environment)
        {
            startInfo.Environment[name] = value;
        }

        using var process = new Process { StartInfo = startInfo };
        Task readers;
        lock (_lock)
        {
            token.ThrowIfCancellationRequested();
            process.Start();
            readers = Task.WhenAll(ReadLinesAsync(process.StandardOutput), ReadLinesAsync(process.StandardError));
            _process = process;
        }
        try
        {
            await process.WaitForExitAsync(token);
            await WaitForReadersAsync(readers);
        }
        finally
        {
            lock (_lock)
            {
                _process = null;
            }
            Kill(process);
        }
    }

    private static async Task WaitForReadersAsync(Task readers)
    {
        try
        {
            await readers.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
    }

    /// <summary>The client could not be started with the restricted token; it is not started at all then.</summary>
    private sealed class LimitedStartException(string message, Exception? inner) : Exception(message, inner);

    private async Task ReadLinesAsync(StreamReader reader)
    {
        try
        {
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                Update(s => ReadLogLine(s, line));
                if (line.IsNotEmpty())
                {
                    // Into SvoRay's log file and its Log page, like a core's output.
                    var shown = FormatLogLine(line, _settings.Secrets);
                    Logging.SaveLog(shown);
                    NoticeManager.Instance.SendMessage(shown + Environment.NewLine);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
        }
    }

    private void Update(Func<SvoRayFreeTurnStatus, SvoRayFreeTurnStatus> change)
    {
        bool changed;
        lock (_lock)
        {
            var next = change(_status);
            changed = next != _status;
            _status = next;
        }
        if (changed)
        {
            StatusChanged?.Invoke();
        }
    }

    private static bool AddToJob(nint processHandle)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }
        try
        {
            lock (_jobLock)
            {
                _job ??= new WindowsJobService();
                return _job.AddProcess(processHandle);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
            return false;
        }
    }

    private static int FindFreeUdpPort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }

    public void Dispose()
    {
        Process? process;
        lock (_lock)
        {
            if (_cts.IsCancellationRequested)
            {
                return;
            }
            _cts.Cancel();
            process = _process;
        }
        if (process is not null)
        {
            Kill(process);
        }
        StatusChanged = null;
    }
}
