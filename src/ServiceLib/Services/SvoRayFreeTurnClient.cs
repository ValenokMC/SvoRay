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
}

/// <summary>What one FreeTurn client is doing, for the FreeTurn panel.</summary>
public sealed record SvoRayFreeTurnStatus
{
    public required string IndexId { get; init; }
    public string Remarks { get; init; } = string.Empty;
    public ESvoRayFreeTurnState State { get; init; } = ESvoRayFreeTurnState.Starting;

    /// <summary>The local page with the captcha, once the client has offered one.</summary>
    public string? CaptchaUrl { get; init; }

    /// <summary>The last error the client reported, without its log prefix.</summary>
    public string? LastError { get; init; }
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
public sealed record SvoRayFreeTurnClientSettings(
    string IndexId,
    string Remarks,
    string ExePath,
    Func<int, IReadOnlyList<string>> BuildArguments);

/// <summary>
/// Runs the FreeTurn client (free-turn-proxy's <c>client.exe</c>) as a hidden child process: it
/// listens on a loopback UDP port and carries what arrives there to the FreeTurn server through
/// the TURN relay of a VK call. The port is picked once and kept, because the core config points
/// at it; when the client exits it is started again after a growing pause. The process sits in a
/// job object, so it ends with SvoRay even when SvoRay is killed.
/// </summary>
public sealed class SvoRayFreeTurnClient : ISvoRayFreeTurnClient
{
    private const string _tag = "SvoRayFreeTurnClient";

    /// <summary>Pauses before each restart; a client that ran for a while starts from the first again.</summary>
    private static readonly TimeSpan[] _restartDelays =
    [
        TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60),
    ];

    private static readonly TimeSpan _healthyRun = TimeSpan.FromMinutes(1);
    private static readonly Lock _jobLock = new();
    private static WindowsJobService? _job;
    private static readonly Regex _captchaUrl = new(@"https?://(?:localhost|127\.0\.0\.1|\[::1\]):\d{1,5}\S*", RegexOptions.CultureInvariant);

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
        _status = new SvoRayFreeTurnStatus { IndexId = settings.IndexId, Remarks = settings.Remarks };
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
            return status with { State = ESvoRayFreeTurnState.Connected, CaptchaUrl = null, LastError = null };
        }
        if (line.Contains("manual captcha solving needed", StringComparison.OrdinalIgnoreCase))
        {
            return status with { State = ESvoRayFreeTurnState.WaitingForCaptcha };
        }
        if (line.Contains("if the browser did not open", StringComparison.OrdinalIgnoreCase))
        {
            var url = _captchaUrl.Match(line);
            return url.Success
                ? status with { State = ESvoRayFreeTurnState.WaitingForCaptcha, CaptchaUrl = url.Value }
                : status with { State = ESvoRayFreeTurnState.WaitingForCaptcha };
        }
        if (line.Contains("received success token", StringComparison.OrdinalIgnoreCase))
        {
            return status with { State = ESvoRayFreeTurnState.Starting, CaptchaUrl = null };
        }

        var error = line.IndexOf("[ERROR]", StringComparison.Ordinal);
        if (error >= 0)
        {
            var text = line[(error + "[ERROR]".Length)..].Trim();
            return status with { LastError = text.Length > 300 ? text[..300] : text };
        }
        return status;
    }

    private async Task RunAsync(CancellationToken token)
    {
        var attempt = 0;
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
            catch (Exception ex)
            {
                Logging.SaveLog(_tag, ex);
                Update(s => s with { LastError = ex.Message });
            }
            if (token.IsCancellationRequested)
            {
                break;
            }

            attempt = DateTime.UtcNow - started >= _healthyRun ? 0 : attempt + 1;
            Update(s => s with { State = ESvoRayFreeTurnState.Restarting, CaptchaUrl = null });
            try
            {
                await Task.Delay(_restartDelays[Math.Min(attempt, _restartDelays.Length - 1)], token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken token)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _settings.ExePath,
            WorkingDirectory = Path.GetDirectoryName(_settings.ExePath) ?? string.Empty,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // One argument each, never a joined string: a value from the link cannot split into more.
        foreach (var argument in _settings.BuildArguments(ListenPort))
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => Update(s => ReadLogLine(s, e.Data));
        process.ErrorDataReceived += (_, e) => Update(s => ReadLogLine(s, e.Data));

        Update(s => s with { State = ESvoRayFreeTurnState.Starting, CaptchaUrl = null });
        lock (_lock)
        {
            token.ThrowIfCancellationRequested();
            process.Start();
            _process = process;
        }
        AddToJob(process);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(token);
            Logging.SaveLog($"{_tag}: the FreeTurn client for {_settings.Remarks} exited with code {process.ExitCode}");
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

    private static void AddToJob(Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        try
        {
            lock (_jobLock)
            {
                _job ??= new WindowsJobService();
                _job.AddProcess(process.Handle);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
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
