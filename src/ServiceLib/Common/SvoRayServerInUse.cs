namespace ServiceLib.Common;

/// <summary>
/// Which server the running core actually sends traffic through when it can fail over on its own
/// (<see cref="SvoRayAutoFailover"/>). Xray names the outbound of every connection in its access
/// lines; sing-box is asked through the Clash API. Each change is logged and published as
/// <see cref="AppEvents.SvoRayServerInUseChanged"/>.
/// </summary>
public sealed class SvoRayServerInUse
{
    public static SvoRayServerInUse Instance { get; } = new();

    private readonly Lock _lock = new();
    private IReadOnlyDictionary<string, string> _members = new Dictionary<string, string>();
    private ECoreType? _coreType;
    private string? _preferredId;
    private string? _tag;

    /// <summary>The running core fails over on its own.</summary>
    public bool IsActive
    {
        get
        {
            lock (_lock)
            {
                return _members.Count > 0;
            }
        }
    }

    public ECoreType? CoreType
    {
        get
        {
            lock (_lock)
            {
                return _members.Count > 0 ? _coreType : null;
            }
        }
    }

    /// <summary>The members by outbound tag (<see cref="SvoRayAutoFailover.Members"/>); empty without the failover.</summary>
    public IReadOnlyDictionary<string, string> Members
    {
        get
        {
            lock (_lock)
            {
                return _members;
            }
        }
    }

    /// <summary>
    /// The server the core uses now: the one it last reported, or the preferred one until it
    /// reports anything. Null without the failover.
    /// </summary>
    public string? InUseId
    {
        get
        {
            lock (_lock)
            {
                return _members.Count == 0 ? null : SvoRayAutoFailover.ServerOf(_members, _tag) ?? _preferredId;
            }
        }
    }

    /// <summary>The server in use when it is not the preferred one: the core moved to a standby.</summary>
    public string? StandbyInUseId
    {
        get
        {
            lock (_lock)
            {
                var inUse = _members.Count == 0 ? null : SvoRayAutoFailover.ServerOf(_members, _tag);
                return inUse is not null && inUse != _preferredId ? inUse : null;
            }
        }
    }

    /// <summary>
    /// A core was started or switched: these are its members, and <paramref name="preferredId"/>
    /// the server SvoRay chose. Until the core reports otherwise that one is taken to be in use.
    /// </summary>
    public void Start(ECoreType coreType, IReadOnlyDictionary<string, string> members, string? preferredId)
    {
        lock (_lock)
        {
            _coreType = coreType;
            _members = members.Count > 0 ? new Dictionary<string, string>(members, StringComparer.Ordinal) : new Dictionary<string, string>();
            _preferredId = preferredId;
            _tag = null;
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            _members = new Dictionary<string, string>();
            _coreType = null;
            _preferredId = null;
            _tag = null;
        }
    }

    /// <summary>
    /// The core reported traffic through the outbound <paramref name="tag"/>. Returns the server
    /// now in use when that is a change, null otherwise (no change, or a tag that is not a server:
    /// direct, block, DNS).
    /// </summary>
    public string? Observe(string? tag)
    {
        string? changedTo;
        string? before;
        lock (_lock)
        {
            if (tag is null || !_members.TryGetValue(tag, out var id))
            {
                return null;
            }
            before = SvoRayAutoFailover.ServerOf(_members, _tag) ?? _preferredId;
            _tag = tag;
            changedTo = id != before ? id : null;
        }
        if (changedTo is not null)
        {
            Logging.SaveLog($"SvoRay auto failover: the core now uses {tag}"
                + (changedTo == _preferredId ? " (the chosen server)" : " (a standby)"));
            AppEvents.SvoRayServerInUseChanged.Publish(changedTo);
        }
        return changedTo;
    }

    /// <summary>A line of the main core's output: Xray's access lines name the outbound of each connection.</summary>
    public string? ObserveCoreLine(string? line)
    {
        if (CoreType != ECoreType.Xray)
        {
            return null;
        }
        return SvoRayCoreTrouble.XrayAccessOutbound(line) is { } tag ? Observe(tag) : null;
    }
}
