namespace ServiceLib.Common;

/// <summary>What one measuring round decided.</summary>
public enum ESvoRayAutoDecision
{
    /// <summary>The server in use stays: it is the fastest, or no other is clearly faster.</summary>
    Keep,

    /// <summary>Move to <see cref="SvoRayAutoChoice.ServerId"/>.</summary>
    Switch,

    /// <summary>No server of the subscription answered; the one in use stays.</summary>
    NoneAnswers,
}

/// <summary>Why a round decided as it did; written to the log.</summary>
public enum ESvoRayAutoReason
{
    /// <summary>Switch: the other server is clearly faster.</summary>
    Faster,

    /// <summary>Switch: the server in use did not answer.</summary>
    CurrentDead,

    /// <summary>Switch: the subscription no longer lists the server in use.</summary>
    CurrentGone,

    /// <summary>Keep: the server in use is the fastest.</summary>
    AlreadyFastest,

    /// <summary>Keep: another is faster, but not by the margin.</summary>
    MarginNotReached,

    /// <summary>Keep: another is clearly faster, but a game is running.</summary>
    GameRunning,

    /// <summary>No server answered.</summary>
    NoneAnswers,
}

/// <param name="Decision">What to do.</param>
/// <param name="ServerId">The server to use after the round: the target of a switch, otherwise
/// the one in use.</param>
/// <param name="Delay">That server's measured delay in ms; 0 or less when it did not answer.</param>
/// <param name="CurrentDelay">The delay of the server in use; 0 or less when it did not answer.</param>
/// <param name="Reason">Why.</param>
public sealed record SvoRayAutoChoice(ESvoRayAutoDecision Decision, string? ServerId, int Delay, int CurrentDelay,
    ESvoRayAutoReason Reason);

/// <summary>
/// "Automatically the fastest server" of a subscription (<see cref="SubItem.AutoFastest"/>).
/// </summary>
/// <remarks>
/// SvoRay does not hand the choice to the core (an Xray balancer with <c>leastPing</c>, a
/// sing-box <c>urltest</c>): those pick a server per connection with no margin, so two servers
/// with a similar delay would take turns and the exit address would change every few minutes,
/// and the app could not say which server is in use. Instead the app measures every server of
/// the subscription the way the Servers page's "Ping all" does - each through a separate test
/// core, not through the tunnel - when the connection comes up and every
/// <see cref="RoundInterval"/>, and sooner when the connection stops answering. It moves only to a
/// server that is clearly faster (<see cref="IsClearlyFaster"/>), or away from one that does not
/// answer, and while a game is running (<see cref="SvoRayRunningGames"/>) only in the second case:
/// a switch closes the open connections, and a match should not end for 30 ms. Game mode being on
/// alone holds nothing - it is usually left on for good. The move itself is the ordinary server switch, which
/// changes the server inside the running core when it can (<see cref="ServerSwitchCandidates"/>),
/// so the tunnel and the kill switch stay up through it.
/// </remarks>
public static class SvoRayAutoServer
{
    /// <summary>The prefix of an automatic row's ID in the home screen's server list.</summary>
    public const string RowIdPrefix = "svoray-auto:";

    /// <summary>How often the servers are measured while connected.</summary>
    public static readonly TimeSpan RoundInterval = TimeSpan.FromMinutes(15);

    /// <summary>How often the running connection is checked between rounds.</summary>
    public static readonly TimeSpan LiveCheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>Failed live checks in a row after which a round runs at once.</summary>
    public const int LiveFailuresBeforeRound = 2;

    /// <summary>
    /// The first round waits this long after the connection comes up, so it does not compete
    /// with the availability check that follows every connect.
    /// </summary>
    public static readonly TimeSpan FirstRoundDelay = TimeSpan.FromSeconds(3);

    /// <summary>A switch needs the other server to be at least this share faster ...</summary>
    public const double MinGainShare = 0.25;

    /// <summary>... and at least this many milliseconds faster.</summary>
    public const int MinGainMs = 30;

    /// <summary>
    /// The margins of the first round after connecting: few connections are open yet, so a
    /// smaller gain is worth the switch.
    /// </summary>
    public const double FirstRoundMinGainShare = 0.10;

    public const int FirstRoundMinGainMs = 10;

    /// <summary>
    /// The most servers measured in one round. Every one is a connection to that server, and a
    /// subscription that lists hundreds is a catalogue, not a set to race.
    /// </summary>
    public const int MaxCandidates = 40;

    public static string RowId(string subId) => RowIdPrefix + subId;

    public static bool TryParseRowId(string? id, out string subId)
    {
        if (id is not null && id.StartsWith(RowIdPrefix, StringComparison.Ordinal) && id.Length > RowIdPrefix.Length)
        {
            subId = id[RowIdPrefix.Length..];
            return true;
        }
        subId = string.Empty;
        return false;
    }

    /// <summary>
    /// A server that takes part: a plain server of a subscription. Groups, chains and custom
    /// configs have no single server to measure, and WireGuard starts AmneziaWG relays with the
    /// config, so a move to or from it is a full restart.
    /// </summary>
    public static bool IsCandidate(ProfileItem profile)
    {
        return profile.IndexId.IsNotEmpty()
            && profile.Subid.IsNotEmpty()
            && !profile.ConfigType.IsComplexType()
            && profile.ConfigType != EConfigType.WireGuard
            && profile.Port > 0
            && profile.IsValid();
    }

    /// <summary>
    /// The servers of subscription <paramref name="subId"/> that take part, in the order given
    /// (the subscription's own). Servers of other subscriptions and servers added on their own -
    /// WARP, FreeTurn - never do.
    /// </summary>
    public static List<ProfileItem> Candidates(string? subId, IEnumerable<ProfileItem> profiles)
    {
        if (subId.IsNullOrEmpty())
        {
            return [];
        }
        return profiles
            .Where(profile => profile.Subid == subId && IsCandidate(profile))
            .DistinctBy(profile => profile.IndexId)
            .Take(MaxCandidates)
            .ToList();
    }

    /// <summary>
    /// What to do after a round.
    /// </summary>
    /// <param name="currentId">The server in use.</param>
    /// <param name="candidateIds">The servers measured, in the subscription's order (ties go to the earlier one).</param>
    /// <param name="delays">Measured delays in ms; missing, 0 or less is "did not answer".</param>
    /// <param name="gameRunning">A game is running: move only away from a server that does not answer.</param>
    /// <param name="firstRound">The first round after connecting, with the smaller margins.</param>
    public static SvoRayAutoChoice Decide(string? currentId, IReadOnlyList<string> candidateIds,
        IReadOnlyDictionary<string, int> delays, bool gameRunning, bool firstRound)
    {
        int DelayOf(string id) => delays.TryGetValue(id, out var delay) ? delay : -1;

        var currentKnown = currentId is not null && candidateIds.Contains(currentId);
        var currentDelay = currentKnown ? DelayOf(currentId!) : -1;
        var best = candidateIds
            .Select((id, order) => (Id: id, Order: order, Delay: DelayOf(id)))
            .Where(t => t.Delay > 0)
            .OrderBy(t => t.Delay)
            .ThenBy(t => t.Order)
            .FirstOrDefault();

        if (best.Id is null)
        {
            return new(ESvoRayAutoDecision.NoneAnswers, currentId, currentDelay, currentDelay, ESvoRayAutoReason.NoneAnswers);
        }
        if (best.Id == currentId)
        {
            return new(ESvoRayAutoDecision.Keep, currentId, currentDelay, currentDelay, ESvoRayAutoReason.AlreadyFastest);
        }

        // Gone from the subscription, or not answering: any server that answers is better.
        if (!currentKnown)
        {
            return new(ESvoRayAutoDecision.Switch, best.Id, best.Delay, currentDelay, ESvoRayAutoReason.CurrentGone);
        }
        if (currentDelay <= 0)
        {
            return new(ESvoRayAutoDecision.Switch, best.Id, best.Delay, currentDelay, ESvoRayAutoReason.CurrentDead);
        }
        if (!IsClearlyFaster(best.Delay, currentDelay, firstRound))
        {
            return new(ESvoRayAutoDecision.Keep, currentId, currentDelay, currentDelay, ESvoRayAutoReason.MarginNotReached);
        }
        return gameRunning
            ? new(ESvoRayAutoDecision.Keep, currentId, currentDelay, currentDelay, ESvoRayAutoReason.GameRunning)
            : new(ESvoRayAutoDecision.Switch, best.Id, best.Delay, currentDelay, ESvoRayAutoReason.Faster);
    }

    /// <summary>
    /// Whether <paramref name="candidate"/> ms is worth leaving <paramref name="current"/> ms for:
    /// faster by both <see cref="MinGainShare"/> and <see cref="MinGainMs"/> (the first round's
    /// smaller margins with <paramref name="firstRound"/>). The margin keeps two servers whose
    /// delays differ by the noise of one measurement from taking turns.
    /// </summary>
    public static bool IsClearlyFaster(int candidate, int current, bool firstRound)
    {
        if (candidate <= 0 || current <= 0)
        {
            return false;
        }
        var share = firstRound ? FirstRoundMinGainShare : MinGainShare;
        var ms = firstRound ? FirstRoundMinGainMs : MinGainMs;
        return current - candidate >= ms && candidate <= current * (1 - share);
    }

    /// <summary>
    /// The server to start with when the automatic choice is turned on while another
    /// subscription's server is in use: the fastest as last measured, else the first.
    /// </summary>
    public static string? InitialChoice(IReadOnlyList<ProfileItem> candidates, Func<string, int> lastDelay)
    {
        return candidates
            .Select((profile, order) => (profile.IndexId, Order: order, Delay: lastDelay(profile.IndexId)))
            .OrderBy(t => t.Delay > 0 ? 0 : 1)
            .ThenBy(t => t.Delay > 0 ? t.Delay : 0)
            .ThenBy(t => t.Order)
            .Select(t => t.IndexId)
            .FirstOrDefault();
    }

    /// <summary>
    /// The row the home screen's selector shows for server <paramref name="currentId"/>: its
    /// subscription's automatic row while that is on, otherwise the server itself.
    /// </summary>
    public static SimpleServerItem? SelectedRow(IReadOnlyList<SimpleServerItem> rows, string? currentId,
        Func<string, bool> isAutoOn)
    {
        var server = rows.FirstOrDefault(row => row.Kind == ESimpleServerItemKind.Server && row.ID == currentId);
        if (server?.SubId is { } subId && isAutoOn(subId)
            && rows.FirstOrDefault(row => row.IsAuto && row.SubId == subId) is { } auto)
        {
            return auto;
        }
        return server;
    }

    /// <summary>
    /// Stores <see cref="SubItem.AutoFastest"/> for one subscription. Only that column is
    /// written: a whole-row save from a copy read earlier would put back what a subscription
    /// refresh has written since. Returns whether the subscription exists.
    /// </summary>
    public static async Task<bool> SetEnabledAsync(string subId, bool enabled)
    {
        return await SQLiteHelper.Instance.ExecuteAsync(
            $"update {nameof(SubItem)} set {nameof(SubItem.AutoFastest)} = ? where {nameof(SubItem.Id)} = ?",
            enabled, subId) > 0;
    }

    /// <summary>
    /// The user picked server <paramref name="indexId"/> by hand. If its subscription chose its
    /// fastest server by itself, it stops doing so - the user wants this one - and the
    /// subscription's label is returned for the notice; otherwise null.
    /// </summary>
    public static async Task<string?> TurnOffForManualChoiceAsync(string indexId)
    {
        var profile = await AppManager.Instance.GetProfileItem(indexId);
        if (profile is null || profile.Subid.IsNullOrEmpty())
        {
            return null;
        }
        var sub = await AppManager.Instance.GetSubItem(profile.Subid);
        if (sub is not { AutoFastest: true } || !await SetEnabledAsync(sub.Id, false))
        {
            return null;
        }
        return SvoRaySubscriptionLabel.For(sub);
    }

    /// <summary>
    /// The server names (or addresses) TUN keeps past the tunnel and the kill switch lets through
    /// for <paramref name="server"/>: with the automatic choice on for its subscription, every
    /// server it may move to, so a move needs neither a new route nor a new firewall rule;
    /// otherwise the server alone.
    /// </summary>
    public static List<string> HostsToKeep(ProfileItem? server, SubItem? sub, IEnumerable<ProfileItem> subscriptionProfiles)
    {
        if (server is null)
        {
            return [];
        }
        var hosts = new List<string>();
        if (server.Address.IsNotEmpty())
        {
            hosts.Add(server.Address.Trim());
        }
        if (sub is { AutoFastest: true } && server.Subid == sub.Id)
        {
            hosts.AddRange(Candidates(sub.Id, subscriptionProfiles)
                .Select(profile => profile.Address?.Trim())
                .Where(address => address.IsNotEmpty())
                .Select(address => address!));
        }
        return hosts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
