namespace ServiceLib.Services;

public enum ESvoRayFreeTurnState
{
    /// <summary>The client is starting or getting the relay credentials.</summary>
    Starting,

    /// <summary>VK asked for a captcha the client could not solve on its own.</summary>
    WaitingForCaptcha,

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
}

/// <summary>What one FreeTurn client is doing, for the FreeTurn panel.</summary>
public sealed record SvoRayFreeTurnStatus
{
    /// <summary>The connection it serves (<see cref="SvoRayFreeTurnManager.KeyOf"/>), the same across subscription refreshes.</summary>
    public required string Key { get; init; }
    public string Remarks { get; init; } = string.Empty;
    public ESvoRayFreeTurnState State { get; init; } = ESvoRayFreeTurnState.Starting;

    /// <summary>The local page with the captcha, once the client has offered one.</summary>
    public string? CaptchaUrl { get; init; }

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
public sealed record SvoRayFreeTurnClientSettings(
    string Key,
    string Remarks,
    string ExePath,
    Func<int, IReadOnlyList<string>> BuildArguments,
    IReadOnlyList<string>? Secrets = null);

/// <summary>
/// Runs the FreeTurn client (free-turn-proxy's <c>client.exe</c>) as a hidden child process: it
/// listens on a loopback UDP port and carries what arrives there to the FreeTurn server through
/// the TURN relay of a VK call. The port is picked once and kept, because the core config points
/// at it; when the client exits it is started again after a growing pause. After
/// <see cref="MaxFailures"/> short runs in a row the state turns to <see cref="ESvoRayFreeTurnState.Failed"/>
/// (with a notice) and the pauses become minutes, longest when the link is invalid (an ended call
/// or a revoked Client ID would otherwise mean VK logins and captchas all day).
/// <para>
/// On Windows the client runs without SvoRay's administrator rights
/// (<see cref="SvoRayLimitedProcess"/>), so its state lands in the user's own profile and not in
/// the program folder. It never opens a browser itself: its PATH holds only its own folder, where
/// neither rundll32 nor cmd is found, and SvoRay offers the captcha page instead. The process sits
/// in a job object, so it ends with SvoRay even when SvoRay is killed.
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
    private static readonly Lock _jobLock = new();
    private static WindowsJobService? _job;
    private static readonly Regex _captchaPage = new(@"^http://(?:localhost|127\.0\.0\.1):(\d{1,5})/?$", RegexOptions.CultureInvariant);

    private readonly SvoRayFreeTurnClientSettings _settings;
    private readonly CancellationTokenSource _cts = new();
    private readonly Lock _lock = new();
    private Process? _process;

    /// <summary>The running client's process id, read and written under <see cref="_lock"/>.</summary>
    private int? _processId;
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
    /// </summary>
    public static SvoRayFreeTurnStatus ReadLogLine(SvoRayFreeTurnStatus status, string? line)
    {
        if (line.IsNullOrEmpty())
        {
            return status;
        }

        if (line!.Contains("TURN allocation up", StringComparison.Ordinal))
        {
            return status with { State = ESvoRayFreeTurnState.Connected, CaptchaUrl = null, LastError = null, Problem = ESvoRayFreeTurnProblem.Unknown };
        }
        if (line.Contains("manual captcha solving needed", StringComparison.OrdinalIgnoreCase))
        {
            return status with { State = ESvoRayFreeTurnState.WaitingForCaptcha };
        }
        // The manual captcha names its local page as the last word of the line. The browser PoW of
        // -advanced-captcha (which SvoRay does not pass) also waits, but its page has a path.
        if (line.Contains("if the browser did not open", StringComparison.OrdinalIgnoreCase)
            || line.Contains("waiting for browser PoW computation", StringComparison.OrdinalIgnoreCase))
        {
            var trimmed = line.TrimEnd();
            var port = CaptchaPort(trimmed[(trimmed.LastIndexOf(' ') + 1)..]);
            // The log only confirms the page is up; what is opened is SvoRay's own constant.
            return port == CaptchaPagePort
                ? status with { State = ESvoRayFreeTurnState.WaitingForCaptcha, CaptchaUrl = CaptchaPageUrl }
                : status with { State = ESvoRayFreeTurnState.WaitingForCaptcha };
        }
        // "Got token from browser" is what 4.2.1 logs once the manual captcha is solved.
        if (line.Contains("received success token", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Got token from browser", StringComparison.OrdinalIgnoreCase)
            || line.Contains("browser PoW received", StringComparison.OrdinalIgnoreCase))
        {
            return status with { State = ESvoRayFreeTurnState.Starting, CaptchaUrl = null };
        }

        var error = line.IndexOf("[ERROR]", StringComparison.Ordinal);
        if (error >= 0)
        {
            var text = line[(error + "[ERROR]".Length)..].Trim();
            return status with
            {
                LastError = text.Length > 300 ? text[..300] : text,
                Problem = ClassifyError(text, status.Problem),
            };
        }
        return status;
    }

    private static readonly string[] _linkMarkers =
    [
        "call is over", "call has ended", "call ended", "call not found", "conference not found",
        "invalid call", "invalid link", "link expired", "link is expired", "expired",
        "forbidden", "unauthorized", "access denied", "client id", "not allowed",
    ];

    private static readonly string[] _networkMarkers =
    [
        "timeout", "timed out", "no such host", "connection refused", "connection reset", "network is unreachable",
        "unreachable", "i/o", "dial", "eof", "broken pipe", "tls", "lookup",
    ];

    /// <summary>
    /// What an [ERROR] line of the client points at. A link problem outranks a network one
    /// (it is the one the user can fix), and an earlier verdict is kept when a line says nothing.
    /// </summary>
    public static ESvoRayFreeTurnProblem ClassifyError(string text, ESvoRayFreeTurnProblem previous)
    {
        if (_linkMarkers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            return ESvoRayFreeTurnProblem.LinkInvalid;
        }
        if (previous != ESvoRayFreeTurnProblem.LinkInvalid && _networkMarkers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)))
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

    /// <summary>The sentence for a Failed client: a bad link and a bad network need different things from the user.</summary>
    public static string DescribeFailure(ESvoRayFreeTurnProblem problem)
    {
        return problem switch
        {
            ESvoRayFreeTurnProblem.LinkInvalid => ResUI.SvoRayFreeTurnStateFailedLink,
            ESvoRayFreeTurnProblem.Network => ResUI.SvoRayFreeTurnStateFailedNetwork,
            _ => ResUI.SvoRayFreeTurnStateFailed,
        };
    }

    /// <summary>The port the FreeTurn client serves its manual captcha page on (captchaListenPort in free-turn-proxy).</summary>
    public const int CaptchaPagePort = 8765;

    /// <summary>The page SvoRay opens for a captcha: a constant, so nothing from the client's log reaches a command line.</summary>
    public const string CaptchaPageUrl = "http://localhost:8765/";

    /// <summary>
    /// <paramref name="next"/>, unless it offers the captcha page that <paramref name="previous"/>
    /// did not and <paramref name="pageIsOurs"/> says another program answers on its port: the
    /// port is fixed in the client, so any program of the user could have taken it first and
    /// would get the VK session the user signs in with. The page is then not offered at all.
    /// </summary>
    public static SvoRayFreeTurnStatus ConfirmCaptchaPage(SvoRayFreeTurnStatus previous, SvoRayFreeTurnStatus next, Func<bool> pageIsOurs)
    {
        if (next.CaptchaUrl is null || next.CaptchaUrl == previous.CaptchaUrl || pageIsOurs())
        {
            return next;
        }
        return next with { CaptchaUrl = null, LastError = string.Format(ResUI.SvoRayFreeTurnCaptchaPortTaken, CaptchaPagePort) };
    }

    /// <summary>Whether the client with <paramref name="processId"/> alone listens on <see cref="CaptchaPagePort"/>.</summary>
    public static bool IsCaptchaPageOf(int? processId)
    {
        if (!OperatingSystem.IsWindows())
        {
            // The owner of a port is only read on Windows, the one system SvoRay ships for.
            return true;
        }
        return processId is { } pid && SvoRayTcpListeners.IsOwnedBy(SvoRayTcpListeners.Current(), CaptchaPagePort, pid);
    }

    /// <summary>
    /// The port of a captcha page, from text that is exactly <c>http://localhost:port</c> (or
    /// 127.0.0.1); null for anything else. Only used to check the client's log line.
    /// </summary>
    public static int? CaptchaPort(string? url)
    {
        var match = _captchaPage.Match(url ?? string.Empty);
        return match.Success && int.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535
            ? port
            : null;
    }

    /// <summary>
    /// The client's environment: SvoRay's own, with PATH cut down to the client's folder, so the
    /// client finds no program to open a browser with, and without the variables SvoRay does not
    /// pass on (<see cref="SvoRayProcessEnvironment"/>).
    /// </summary>
    public static Dictionary<string, string> BuildEnvironment(System.Collections.IDictionary current, string exeFolder)
    {
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in current)
        {
            if (entry.Key is string name && entry.Value is string value && !SvoRayProcessEnvironment.IsUnsafe(name))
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

    private async Task RunAsync(CancellationToken token)
    {
        var failures = 0;
        while (!token.IsCancellationRequested)
        {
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
                Update(s => s with { State = ESvoRayFreeTurnState.Failed, CaptchaUrl = null, LastError = ex.Message });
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

            failures = DateTime.UtcNow - started >= _healthyRun ? 0 : failures + 1;
            var delay = RestartDelay(failures, Status.Problem);
            if (failures >= MaxFailures)
            {
                Update(s => s with { State = ESvoRayFreeTurnState.Failed, CaptchaUrl = null });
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
                Update(s => s with { State = ESvoRayFreeTurnState.Restarting, CaptchaUrl = null });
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

        Update(s => s with { State = ESvoRayFreeTurnState.Starting, CaptchaUrl = null });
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
                _processId = limited.Process.Id;
                readers = Task.WhenAll(ReadLinesAsync(limited.Output), ReadLinesAsync(limited.Error));
                _process = limited.Process;
            }
            catch
            {
                _processId = null;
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
                _processId = null;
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
            _processId = process.Id;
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
                _processId = null;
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
                var refused = false;
                Update(s =>
                {
                    var read = ReadLogLine(s, line);
                    var next = ConfirmCaptchaPage(s, read, () => IsCaptchaPageOf(_processId));
                    refused = read.CaptchaUrl is not null && next.CaptchaUrl is null;
                    return next;
                });
                if (refused)
                {
                    Logging.SaveLog($"{_tag}: another program listens on the captcha port {CaptchaPagePort}; the page is not offered");
                }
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
