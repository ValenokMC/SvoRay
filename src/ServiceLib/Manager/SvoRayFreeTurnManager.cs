namespace ServiceLib.Manager;

/// <summary>
/// Owns the FreeTurn client of each FreeTurn profile, the way <see cref="AwgRelayManager"/> owns
/// the AmneziaWG relays: writing a core config asks <see cref="TryResolveEndpoint"/> where the
/// WireGuard traffic of the profile goes, and the answer is the loopback port of its FreeTurn
/// client. A client asked for again with the same settings keeps running, so writing a new
/// config never drops the relay; <see cref="MarkStale"/> and <see cref="StopStale"/> around a core
/// restart close the clients the new config no longer uses.
/// <para>
/// Only the config the core runs may start a client (<see cref="AllowStart"/>): a delay test or
/// any other generated config reuses a client that already runs, or gets a dead end, so testing
/// a list of servers never logs into VK calls or asks for a captcha.
/// </para>
/// </summary>
public sealed class SvoRayFreeTurnManager
{
    private static readonly Lazy<SvoRayFreeTurnManager> _instance = new(() => new());
    public static SvoRayFreeTurnManager Instance => _instance.Value;
    private const string _tag = "SvoRayFreeTurnManager";

    public const string ClientExeName = "freeturn-client.exe";
    public const string ClientFolder = "freeturn";

    /// <summary>
    /// Where a FreeTurn profile goes while its client cannot run: the discard port on loopback,
    /// so WireGuard sends nothing anywhere, and least of all straight to the server.
    /// </summary>
    public static readonly (string Address, int Port) DeadEnd = (IPAddress.Loopback.ToString(), 9);

    /// <summary>Raised with the profile's IndexId when a FreeTurn profile cannot start without a call link.</summary>
    public static readonly EventChannel<string> SetupRequested = new();

    /// <summary>Asks for a reconnect, after the call link of the running FreeTurn profile changed.</summary>
    public static readonly EventChannel<RxVoid> ReloadRequested = new();

    private static readonly AsyncLocal<bool> _startAllowed = new();

    private sealed class Entry(ISvoRayFreeTurnClient client)
    {
        public ISvoRayFreeTurnClient Client { get; } = client;
        public bool InUse { get; set; } = true;
    }

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Entry> _clients = [];

    /// <summary>Starts a client; replaced in tests.</summary>
    public Func<SvoRayFreeTurnClientSettings, ISvoRayFreeTurnClient> CreateClient { get; set; } =
        settings => new SvoRayFreeTurnClient(settings);

    /// <summary>
    /// The FreeTurn client SvoRay ships, in the program folder; replaced in tests. Not the copy in
    /// the data folder the cores run from: SvoRay runs elevated, and only administrators can
    /// change the program folder, while any program of the user can write to the data folder.
    /// </summary>
    public Func<string> FindClientExe { get; set; } = DefaultClientExe;

    public static string DefaultClientExe()
    {
        return Path.Combine(Utils.GetBaseDirectory("bin"), ClientFolder, ClientExeName);
    }

    /// <summary>The client's path when it is installed; for the TUN rule that sends its own traffic around the tunnel.</summary>
    public string? InstalledClientExe()
    {
        var exe = FindClientExe();
        return File.Exists(exe) ? exe : null;
    }

    /// <summary>Raised from any thread when a client starts, stops or changes its status.</summary>
    public event Action? Changed;

    /// <summary>
    /// Lets the config generation inside the returned scope start FreeTurn clients. The flag
    /// follows the async flow, so only the work awaited inside the scope sees it.
    /// </summary>
    public static IDisposable AllowStart()
    {
        var previous = _startAllowed.Value;
        _startAllowed.Value = true;
        return new Scope(() => _startAllowed.Value = previous);
    }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _clients.Count;
            }
        }
    }

    /// <summary>
    /// Where the core should send <paramref name="node"/>'s WireGuard traffic; null for a profile
    /// that is not a FreeTurn one.
    /// </summary>
    public (string Address, int Port)? TryResolveEndpoint(ProfileItem node)
    {
        if (!SvoRayFreeTurnFmt.IsFreeTurn(node))
        {
            return null;
        }
        var link = SvoRayFreeTurnFmt.GetLink(node);
        if (link is null)
        {
            Logging.SaveLog($"{_tag}: the FreeTurn link of {node.Remarks} no longer reads");
            return DeadEnd;
        }

        var extra = node.GetProtocolExtra();
        var callLink = extra.FreeTurnCallLink;
        var key = $"{node.IndexId}|{extra.FreeTurnLink}|{callLink}";
        lock (_lock)
        {
            if (_clients.TryGetValue(key, out var entry))
            {
                entry.InUse = true;
                return (IPAddress.Loopback.ToString(), entry.Client.ListenPort);
            }
        }

        if (!_startAllowed.Value)
        {
            return DeadEnd;
        }
        if (link.NeedsCallLink && !SvoRayFreeTurnLink.IsCallLink(callLink))
        {
            Logging.SaveLog($"{_tag}: {node.Remarks} has no VK call link yet");
            SetupRequested.Publish(node.IndexId);
            return DeadEnd;
        }
        var exe = FindClientExe();
        if (!File.Exists(exe))
        {
            Logging.SaveLog($"{_tag}: the FreeTurn client is missing: {exe}");
            return DeadEnd;
        }

        ISvoRayFreeTurnClient client;
        try
        {
            client = CreateClient(new SvoRayFreeTurnClientSettings(node.IndexId, node.Remarks, exe,
                port => link.BuildArguments(port, callLink)));
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
            return DeadEnd;
        }
        client.StatusChanged += RaiseChanged;
        lock (_lock)
        {
            _clients[key] = new Entry(client);
        }
        RaiseChanged();
        return (IPAddress.Loopback.ToString(), client.ListenPort);
    }

    /// <summary>What every running client does now.</summary>
    public IReadOnlyList<SvoRayFreeTurnStatus> GetStatuses()
    {
        lock (_lock)
        {
            return _clients.Values.Select(entry => entry.Client.Status).ToList();
        }
    }

    /// <summary>Before a config is written: every client counts as unused until asked for again.</summary>
    public void MarkStale()
    {
        lock (_lock)
        {
            foreach (var entry in _clients.Values)
            {
                entry.InUse = false;
            }
        }
    }

    /// <summary>Stops the clients nothing asked for since <see cref="MarkStale"/>.</summary>
    public void StopStale()
    {
        Stop(entry => !entry.InUse);
    }

    public void StopAll()
    {
        Stop(_ => true);
    }

    private void Stop(Func<Entry, bool> which)
    {
        List<Entry> stopped;
        lock (_lock)
        {
            var keys = _clients.Where(item => which(item.Value)).Select(item => item.Key).ToList();
            stopped = keys.Select(key => _clients[key]).ToList();
            foreach (var key in keys)
            {
                _clients.Remove(key);
            }
        }
        foreach (var entry in stopped)
        {
            entry.Client.StatusChanged -= RaiseChanged;
            entry.Client.Dispose();
        }
        if (stopped.Count > 0)
        {
            RaiseChanged();
        }
    }

    private void RaiseChanged()
    {
        Changed?.Invoke();
    }

    private sealed class Scope(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose()
        {
            Interlocked.Exchange(ref _dispose, null)?.Invoke();
        }
    }
}
