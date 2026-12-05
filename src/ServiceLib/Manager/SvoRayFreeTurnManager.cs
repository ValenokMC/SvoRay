namespace ServiceLib.Manager;

/// <summary>
/// Owns the FreeTurn clients, the way <see cref="AwgRelayManager"/> owns the AmneziaWG relays:
/// writing a core config asks <see cref="TryResolveEndpoint"/> where the WireGuard traffic of a
/// FreeTurn profile goes, and the answer is the loopback port of a FreeTurn client. A client is
/// known by its connection (<see cref="KeyOf"/>: the link and the call link), not by the profile
/// id, so a subscription refresh that re-adds the same profile under a new id keeps the client,
/// its port and therefore the core config. <see cref="MarkStale"/> and <see cref="StopStale"/>
/// around a core restart close the clients the new config no longer uses.
/// <para>
/// Only the config the core runs (<see cref="AllowStart"/>) reaches a client. Any other config,
/// such as a delay test, gets a dead end: the client relays replies to the last local sender
/// only, so a test through the running client would take over the live tunnel, and starting a
/// client for a test would log into VK calls.
/// </para>
/// <para>
/// A connection through a VK call needs the user's VK web session (<see cref="VkSession"/>); its
/// client waits for the sign-in when there is none, and <see cref="LoginRequested"/> asks the
/// app to offer it.
/// </para>
/// </summary>
public sealed class SvoRayFreeTurnManager
{
    private static readonly Lazy<SvoRayFreeTurnManager> _instance = new(() => new());
    public static SvoRayFreeTurnManager Instance => _instance.Value;
    private const string _tag = "SvoRayFreeTurnManager";

    public const string ClientExeName = "freeturn-client.exe";
    public const string ClientFolder = "freeturn";

    /// <summary>The GitHub repository the client comes from (build/cores.json downloads its releases).</summary>
    public const string ClientRepository = "hackdiaz-dev/free-turn-proxy";

    /// <summary>
    /// Where a FreeTurn profile goes while its client cannot run: the discard port on loopback,
    /// so WireGuard sends nothing anywhere, and least of all straight to the server.
    /// </summary>
    public static readonly (string Address, int Port) DeadEnd = (IPAddress.Loopback.ToString(), 9);

    /// <summary>Raised with a profile's IndexId when its FreeTurn connection cannot start without a call link.</summary>
    public static readonly EventChannel<string> SetupRequested = new();

    /// <summary>
    /// Raised with a profile's IndexId when its client starts waiting for the VK sign-in (no
    /// session saved, or VK turned it down); once per wait.
    /// </summary>
    public static readonly EventChannel<string> LoginRequested = new();

    /// <summary>Asks for a reconnect, after the call link of the running FreeTurn profile changed.</summary>
    public static readonly EventChannel<RxVoid> ReloadRequested = new();

    private static readonly AsyncLocal<StartScope?> _scope = new();

    private sealed class Entry(ISvoRayFreeTurnClient client, string indexId)
    {
        public ISvoRayFreeTurnClient Client { get; } = client;
        public string IndexId { get; set; } = indexId;
        public bool InUse { get; set; } = true;
        public ESvoRayFreeTurnState LastState { get; set; } = client.Status.State;
        public bool LoginAnnounced { get; set; }
    }

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Entry> _clients = [];

    /// <summary>Starts a client; replaced in tests.</summary>
    public Func<SvoRayFreeTurnClientSettings, ISvoRayFreeTurnClient> CreateClient { get; set; } =
        settings => new SvoRayFreeTurnClient(settings);

    /// <summary>
    /// The FreeTurn client SvoRay ships, in the program folder's bin with the cores
    /// (<see cref="Utils.GetCoreBinPath"/>); replaced in tests. It starts only when
    /// <see cref="SvoRayCoreGuard"/> finds that folder locked to administrators, like a core.
    /// </summary>
    public Func<string> FindClientExe { get; set; } = DefaultClientExe;

    public static string DefaultClientExe()
    {
        return Utils.GetCoreBinPath(ClientExeName, ClientFolder);
    }

    /// <summary>The client's path when it is installed; for the TUN rule that sends its own traffic around the tunnel.</summary>
    public string? InstalledClientExe()
    {
        var exe = FindClientExe();
        return File.Exists(exe) ? exe : null;
    }

    /// <summary>Raised from any thread when a client starts, stops or changes its status.</summary>
    public event Action? Changed;

    /// <summary>The user's VK web session the clients of VK calls are given; replaced in tests.</summary>
    public Func<SvoRayVkSession> GetVkSession { get; set; } = () => SvoRayVkSession.Instance;

    /// <summary>The expert options over the links (Bypass page); replaced in tests.</summary>
    public Func<SvoRayFreeTurnOptions> GetOptions { get; set; } =
        () => SvoRayFreeTurnOptions.From(AppManager.Instance.Config?.SvoRayItem);

    /// <summary>
    /// The connection a FreeTurn profile stands for: the same link and call link share one client,
    /// as long as the expert options stay the same.
    /// </summary>
    public static string KeyOf(ProfileItem node) => KeyOf(node, Instance.GetOptions());

    private static string KeyOf(ProfileItem node, SvoRayFreeTurnOptions options)
    {
        var extra = node.GetProtocolExtra();
        var key = $"{extra.FreeTurnLink}|{extra.FreeTurnCallLink}";
        return options.Key.IsNullOrEmpty() ? key : $"{key}|{options.Key}";
    }

    /// <summary>
    /// Lets the config generation inside the returned scope reach and start FreeTurn clients. The
    /// scope follows the async flow, so only the work awaited inside it sees it.
    /// <see cref="StartScope.Abandon"/> stops the clients it started, for a config that failed.
    /// </summary>
    public static StartScope AllowStart()
    {
        var scope = new StartScope(_scope.Value);
        _scope.Value = scope;
        return scope;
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
        var scope = _scope.Value;
        if (scope is null)
        {
            return DeadEnd;
        }
        var link = SvoRayFreeTurnFmt.GetLink(node);
        if (link is null)
        {
            Logging.SaveLog($"{_tag}: the FreeTurn link of {node.Remarks} no longer reads");
            return DeadEnd;
        }

        var callLink = node.GetProtocolExtra().FreeTurnCallLink;
        if (link.NeedsCallLink && !SvoRayFreeTurnLink.IsCallLink(callLink))
        {
            Logging.SaveLog($"{_tag}: {node.Remarks} has no VK call link yet");
            SetupRequested.Publish(node.IndexId);
            return DeadEnd;
        }

        var options = GetOptions();
        link = options.ApplyTo(link);
        var key = KeyOf(node, options);
        int port;
        string? refused = null;
        ISvoRayFreeTurnClient? gaveUp = null;
        lock (_lock)
        {
            if (_clients.TryGetValue(key, out var entry))
            {
                if (entry.Client.Status.State != ESvoRayFreeTurnState.Failed)
                {
                    entry.InUse = true;
                    entry.IndexId = node.IndexId;
                    return (IPAddress.Loopback.ToString(), entry.Client.ListenPort);
                }
                // A client that gave up stays down until the next connect, which is this one.
                _clients.Remove(key);
                gaveUp = entry.Client;
            }

            var exe = FindClientExe();
            if (!File.Exists(exe))
            {
                Logging.SaveLog($"{_tag}: the FreeTurn client is missing: {exe}");
                port = -1;
            }
            else if (SvoRayCoreGuard.FindProblem(exe) is { } problem)
            {
                // Like a core: not started from a folder a program of the user could have changed.
                refused = SvoRayCoreGuard.RefusedMessage(exe, problem);
                port = -1;
            }
            else
            {
                try
                {
                    var session = link.NeedsVkSession(callLink) ? GetVkSession() : null;
                    // The session file's path names the user's profile folder: masked in the log too.
                    var client = CreateClient(new SvoRayFreeTurnClientSettings(key, node.Remarks, exe,
                        listenPort => link.BuildArguments(listenPort, callLink, session?.FilePath),
                        new[] { callLink, link.ObfKey, link.ClientId, session?.FilePath, session?.Folder }.OfType<string>().ToList(),
                        session));
                    var added = new Entry(client, node.IndexId);
                    client.StatusChanged += () => OnStatusChanged(added);
                    _clients[key] = added;
                    scope.Started.Add(key);
                    port = client.ListenPort;
                }
                catch (Exception ex)
                {
                    Logging.SaveLog(_tag, ex);
                    port = -1;
                }
            }
        }
        gaveUp?.Dispose();
        if (refused is not null)
        {
            // Not only in the log: the connection fails and the user has to act.
            Logging.SaveLog(refused);
            NoticeManager.Instance.Enqueue(refused);
        }
        RaiseChanged();
        return port > 0 ? (IPAddress.Loopback.ToString(), port) : DeadEnd;
    }

    /// <summary>What every running client does now.</summary>
    public IReadOnlyList<SvoRayFreeTurnStatus> GetStatuses()
    {
        lock (_lock)
        {
            return _clients.Values.Select(entry => entry.Client.Status).ToList();
        }
    }

    /// <summary>What the client of <paramref name="profile"/>'s connection does; null when none runs.</summary>
    public SvoRayFreeTurnStatus? GetStatus(ProfileItem profile)
    {
        lock (_lock)
        {
            return _clients.TryGetValue(KeyOf(profile), out var entry) ? entry.Client.Status : null;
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
        Stop((_, entry) => !entry.InUse);
    }

    public void StopAll()
    {
        Stop((_, _) => true);
    }

    private void Stop(Func<string, Entry, bool> which)
    {
        List<Entry> stopped;
        lock (_lock)
        {
            var keys = _clients.Where(item => which(item.Key, item.Value)).Select(item => item.Key).ToList();
            stopped = keys.Select(key => _clients[key]).ToList();
            foreach (var key in keys)
            {
                _clients.Remove(key);
            }
        }
        foreach (var entry in stopped)
        {
            entry.Client.Dispose();
        }
        if (stopped.Count > 0)
        {
            RaiseChanged();
        }
    }

    private void OnStatusChanged(Entry entry)
    {
        string? askFor = null;
        lock (_lock)
        {
            var status = entry.Client.Status;
            if (status.State != ESvoRayFreeTurnState.WaitingForVkLogin)
            {
                entry.LoginAnnounced = false;
            }
            else if (!entry.LoginAnnounced)
            {
                // Once per wait: the sign-in window, the home screen and the tray offer it.
                entry.LoginAnnounced = true;
                askFor = entry.IndexId;
            }
            entry.LastState = status.State;
        }
        if (askFor is not null)
        {
            LoginRequested.Publish(askFor);
        }
        RaiseChanged();
    }

    /// <summary>Whether a running client waits for the VK sign-in.</summary>
    public bool IsWaitingForVkLogin()
    {
        return GetStatuses().Any(status => status.State == ESvoRayFreeTurnState.WaitingForVkLogin);
    }

    private void RaiseChanged()
    {
        Changed?.Invoke();
    }

    /// <summary>One run of config generation that may start FreeTurn clients.</summary>
    public sealed class StartScope : IDisposable
    {
        private readonly StartScope? _previous;
        private bool _disposed;

        internal StartScope(StartScope? previous)
        {
            _previous = previous;
        }

        /// <summary>The clients this scope started, by key.</summary>
        internal List<string> Started { get; } = [];

        /// <summary>Stops the clients this scope started: the config that wanted them is not used.</summary>
        public void Abandon()
        {
            var started = Started.ToHashSet();
            Started.Clear();
            if (started.Count > 0)
            {
                Instance.Stop((key, _) => started.Contains(key));
            }
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _scope.Value = _previous;
            }
        }
    }
}
