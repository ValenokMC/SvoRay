using System.Collections.ObjectModel;

namespace ServiceLib.Common;

/// <summary>What happened to a folder offered to <see cref="SvoRayRoutingDraft.TryAddGameFolder"/>.</summary>
public enum ESvoRayGameFolderAdd
{
    Added,

    /// <summary>The folder does not exist (any more).</summary>
    Missing,

    /// <summary>A drive root, Windows, the user profile and the like: far more than games.</summary>
    TooBroad,

    /// <summary>SvoRay's own folder.</summary>
    SvoRay,

    /// <summary>The same folder is on the list already.</summary>
    AlreadyListed
}

/// <summary>
/// The user's own routing choices (the basic part of the Routing page) while they are being
/// edited: whether the subscription's rules apply, how the domain list applies, the domains and
/// the folders game mode sends direct. Loaded from <see cref="SvoRayItem"/>, written back by
/// <see cref="ApplyTo"/> only on save, so an edit can be discarded by loading again.
/// </summary>
/// <remarks>
/// Domains compare without case, as the routing profile does; folders compare by their real
/// spelling on disk (<see cref="SvoRayGames.ExactCase"/>), so "D:\games" and "D:\Games" are one.
/// </remarks>
public sealed class SvoRayRoutingDraft
{
    private ESvoRayRoutingMode _mode;
    private bool _useServerRouting;
    private bool _bypassTorrents;
    private ESvoRayRoutingMode _savedMode;
    private bool _savedUseServerRouting;
    private bool _savedBypassTorrents;
    private List<string> _savedDomains = [];
    private List<string> _savedGameFolders = [];
    private bool _loading;

    public SvoRayRoutingDraft()
    {
        Domains.CollectionChanged += (_, _) => RaiseChanged();
        GameFolders.CollectionChanged += (_, _) => RaiseChanged();
    }

    /// <summary>Raised when any value changes, loading included.</summary>
    public event EventHandler? Changed;

    public ObservableCollection<string> Domains { get; } = [];

    public ObservableCollection<string> GameFolders { get; } = [];

    public ESvoRayRoutingMode Mode
    {
        get => _mode;
        set
        {
            if (_mode != value)
            {
                _mode = value;
                RaiseChanged();
            }
        }
    }

    public bool UseServerRouting
    {
        get => _useServerRouting;
        set
        {
            if (_useServerRouting != value)
            {
                _useServerRouting = value;
                RaiseChanged();
            }
        }
    }

    public bool BypassTorrents
    {
        get => _bypassTorrents;
        set
        {
            if (_bypassTorrents != value)
            {
                _bypassTorrents = value;
                RaiseChanged();
            }
        }
    }

    /// <summary>Whether anything differs from what was loaded last.</summary>
    public bool HasChanges =>
        _mode != _savedMode
        || _useServerRouting != _savedUseServerRouting
        || _bypassTorrents != _savedBypassTorrents
        || !Domains.SequenceEqual(_savedDomains, StringComparer.Ordinal)
        || !GameFolders.SequenceEqual(_savedGameFolders, StringComparer.Ordinal);

    /// <summary>Takes the saved values; the draft then has no changes.</summary>
    public void Load(SvoRayItem settings)
    {
        _loading = true;
        try
        {
            _savedMode = settings.RoutingMode;
            _savedUseServerRouting = settings.UseServerRouting;
            _savedBypassTorrents = settings.BypassTorrents;
            _savedDomains = [.. settings.RuleDomains ?? []];
            _savedGameFolders = [.. settings.CustomGameFolders ?? []];

            _mode = _savedMode;
            _useServerRouting = _savedUseServerRouting;
            _bypassTorrents = _savedBypassTorrents;
            Replace(Domains, _savedDomains);
            Replace(GameFolders, _savedGameFolders);
        }
        finally
        {
            _loading = false;
        }
        RaiseChanged();
    }

    /// <summary>
    /// Writes the draft into the settings (copies of the lists, never the draft's own). The draft
    /// keeps its changes until <see cref="Load"/> takes the settings as saved, so a save that
    /// fails further on leaves them to try again.
    /// </summary>
    public void ApplyTo(SvoRayItem settings)
    {
        settings.RoutingMode = _mode;
        settings.UseServerRouting = _useServerRouting;
        settings.BypassTorrents = _bypassTorrents;
        settings.RuleDomains = [.. Domains];
        settings.CustomGameFolders = [.. GameFolders];
    }

    /// <summary>Adds the domains not listed yet; returns how many were new.</summary>
    public int AddDomains(IEnumerable<string> domains)
    {
        var added = 0;
        foreach (var domain in domains)
        {
            if (domain.IsNullOrEmpty() || Domains.Contains(domain, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }
            Domains.Add(domain);
            added++;
        }
        return added;
    }

    public bool RemoveDomain(string domain) => Domains.Remove(domain);

    /// <summary>
    /// Empties the list in one step; returns how many domains it held. Like any other edit it
    /// waits for the save, so it can still be discarded.
    /// </summary>
    public int ClearDomains()
    {
        var count = Domains.Count;
        if (count > 0)
        {
            Domains.Clear();
        }
        return count;
    }

    /// <summary>
    /// The preset for Russia only makes sense as a bypass list, so a draft left in the opposite
    /// mode, or with the list switched off, is switched over rather than quietly producing the
    /// reverse of what the button promises, or nothing at all. Adds the built-in set; returns how
    /// many were new and whether the mode changed.
    /// </summary>
    public (int Added, bool ModeSwitched) AddRussiaPreset()
    {
        var switched = _mode != ESvoRayRoutingMode.BypassListed;
        Mode = ESvoRayRoutingMode.BypassListed;
        return (AddDomains(SvoRayRoutingHandler.RussiaPreset), switched);
    }

    /// <summary>
    /// Keeps a folder only when game mode may use it: it exists, it is narrower than a system
    /// folder, it is not SvoRay's own, and it is not listed yet. Stored in its real spelling.
    /// </summary>
    public ESvoRayGameFolderAdd TryAddGameFolder(string? folder)
    {
        switch (SvoRayGames.CheckCustomFolder(folder))
        {
            case ESvoRayFolderCheck.Missing:
                return ESvoRayGameFolderAdd.Missing;
            case ESvoRayFolderCheck.TooBroad:
                return ESvoRayGameFolderAdd.TooBroad;
            case ESvoRayFolderCheck.Ok:
                break;
            default:
                return ESvoRayGameFolderAdd.SvoRay;
        }

        var final = SvoRayGames.ExactCase(folder) ?? folder!;
        if (GameFolders.Any(f => string.Equals(SvoRayGames.ExactCase(f) ?? f, final, StringComparison.OrdinalIgnoreCase)))
        {
            return ESvoRayGameFolderAdd.AlreadyListed;
        }

        GameFolders.Add(final);
        return ESvoRayGameFolderAdd.Added;
    }

    public bool RemoveGameFolder(string folder) => GameFolders.Remove(folder);

    private static void Replace(ObservableCollection<string> target, IEnumerable<string> values)
    {
        target.Clear();
        foreach (var value in values)
        {
            target.Add(value);
        }
    }

    private void RaiseChanged()
    {
        if (!_loading)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
