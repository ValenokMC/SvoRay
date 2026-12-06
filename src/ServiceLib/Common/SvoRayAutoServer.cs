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

/// <summary>What a change of the selected row in a server selector asks for.</summary>
public enum ESvoRaySelectionIntent
{
    /// <summary>Nothing: the list only shows what is in use, or the row is no choice.</summary>
    None,

    /// <summary>A server picked by hand.</summary>
    Server,

    /// <summary>A subscription's "Auto" row: its automatic choice of the fastest server.</summary>
    Auto,
}

/// <summary>Why a round decided as it did; written to the log.</summary>
public enum ESvoRayAutoReason
{
    /// <summary>Switch: the other server is clearly faster.</summary>
    Faster,

    /// <summary>Switch: the server in use did not answer.</summary>
    CurrentDead,

    /// <summary>
    /// Keep: the server in use does not take part (WireGuard, not valid, past the limit):
    /// the automatic choice does not move away from what it cannot measure against.
    /// </summary>
    NotTakingPart,

    /// <summary>Keep: the server in use is the fastest.</summary>
    AlreadyFastest,

    /// <summary>Keep: another is faster, but not by the margin.</summary>
    MarginNotReached,

    /// <summary>Keep: another is clearly faster, but a game is running.</summary>
    GameRunning,

    /// <summary>No server answered.</summary>
    NoneAnswers,

    /// <summary>
    /// Keep: a move was due but is held back - the server in use has not failed twice in a row
    /// yet, or the last automatic move was too recent (<see cref="SvoRayAutoServer.MayMove"/>).
    /// </summary>
    MoveHeld,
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
/// alone holds nothing - it is usually left on for good. The servers the running core can switch
/// to in place take part (<see cref="Candidates"/>), and the move itself is the ordinary server
/// switch, which changes the server inside the running core (<see cref="ServerSwitchCandidates"/>),
/// so the tunnel and the kill switch stay up through it - unless the config cannot be switched in
/// place at all (a subscription's proxy chain, a pre-socks core), when it restarts as a manual
/// switch does. The servers of the other core (Reality on Xray, TUIC on sing-box) are measured
/// and moved to only when the server in use and every server of its core stop answering: that
/// move restarts the core, as a manual pick of such a server does, and the kill switch holds
/// through it. Nothing is let past the tunnel or the kill switch for the other servers: the
/// cores reach them directly as programs, and the kill switch's allowance for "the server" follows
/// the server in use.
/// </remarks>
public static class SvoRayAutoServer
{
    /// <summary>The prefix of an automatic row's ID in the home screen's server list.</summary>
    public const string RowIdPrefix = "svoray-auto:";

    /// <summary>How often the servers are measured while connected.</summary>
    public static readonly TimeSpan RoundInterval = TimeSpan.FromMinutes(15);

    /// <summary>How often the servers are measured while connected; longer on a metered connection.</summary>
    public static TimeSpan RoundIntervalFor(bool metered) => SvoRayMetered.Stretch(RoundInterval, metered);

    /// <summary>How often the running connection is checked between rounds.</summary>
    public static readonly TimeSpan LiveCheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>Failed live checks in a row after which a round runs at once.</summary>
    public const int LiveFailuresBeforeRound = SvoRayLiveness.FailuresForNoResponse;

    /// <summary>
    /// The least time between two automatic moves for speed: a server that is only a little
    /// better now may not be in a minute, and every move closes the open connections.
    /// </summary>
    public static readonly TimeSpan MinSwitchInterval = TimeSpan.FromMinutes(10);

    /// <summary>The same for a move away from a server that does not answer.</summary>
    public static readonly TimeSpan MinDeadSwitchInterval = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Whether an automatic move may happen now: a move away from a server that does not answer
    /// needs <see cref="SvoRayLiveness.FailuresForNoResponse"/> failed live checks in a row (one
    /// noisy probe must not switch the server), and any move waits out the minimum time since the
    /// last automatic one. Not a move at all: always allowed.
    /// </summary>
    public static bool MayMove(SvoRayAutoChoice choice, int liveFailures, DateTime? lastMoveUtc, DateTime nowUtc,
        out string? why)
    {
        why = null;
        if (choice.Decision != ESvoRayAutoDecision.Switch)
        {
            return true;
        }
        var dead = choice.Reason == ESvoRayAutoReason.CurrentDead;
        if (dead && liveFailures < SvoRayLiveness.FailuresForNoResponse)
        {
            why = $"the server in use failed {liveFailures} of {SvoRayLiveness.FailuresForNoResponse} checks, waiting for the next";
            return false;
        }
        var minimum = dead ? MinDeadSwitchInterval : MinSwitchInterval;
        if (lastMoveUtc is { } last && nowUtc - last < minimum)
        {
            why = $"the last automatic move was less than {minimum.TotalMinutes:0} min ago";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Whether failing live checks start a round that may move the server: only for a
    /// subscription with the automatic choice on - without it the connection is only reported
    /// on, never switched - after <see cref="SvoRayLiveness.FailuresForNoResponse"/> failures in a
    /// row, and when the backoff of failed rounds allows it.
    /// </summary>
    public static bool ShouldRunDeadRound(bool autoOn, int liveFailures, int roundFailures, DateTime? lastRoundUtc,
        DateTime nowUtc, bool hasGateway)
    {
        return autoOn
            && liveFailures >= SvoRayLiveness.FailuresForNoResponse
            && SvoRayProbeBackoff.IsDue(roundFailures, lastRoundUtc, nowUtc, hasGateway);
    }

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
    /// (the subscription's own), at most <see cref="MaxCandidates"/>. Servers of other
    /// subscriptions and servers added on their own - WARP, FreeTurn - never do.
    /// </summary>
    /// <param name="current">
    /// The server in use, with <paramref name="coreTypeOf"/>: the servers the running core can
    /// switch to in place take part (<see cref="ServerSwitchCandidates.Select"/>: the same core, a
    /// protocol and transport it runs), and after them the servers the other core runs
    /// (<see cref="OtherCoreIds"/>), which a move reaches only by restarting the core and which
    /// <see cref="Decide"/> uses only to leave a server that does not answer when nothing on the
    /// running core does. The server in use is always among them when it takes part itself.
    /// Without them - for a count, or a subscription not in use yet - every plain server takes part.
    /// </param>
    public static List<ProfileItem> Candidates(string? subId, IEnumerable<ProfileItem> profiles,
        ProfileItem? current = null, Func<ProfileItem, ECoreType>? coreTypeOf = null)
    {
        if (subId.IsNullOrEmpty())
        {
            return [];
        }
        var plain = profiles
            .Where(profile => profile.Subid == subId && IsCandidate(profile))
            .DistinctBy(profile => profile.IndexId)
            .ToList();
        if (current is null || coreTypeOf is null)
        {
            return plain.Take(MaxCandidates).ToList();
        }
        if (current.Subid != subId || !plain.Any(profile => profile.IndexId == current.IndexId))
        {
            return [];
        }

        var switchable = ServerSwitchCandidates.Select(current, plain, coreTypeOf)
            .Select(profile => profile.IndexId)
            .ToHashSet();
        var others = plain
            .Where(profile => profile.IndexId != current.IndexId && switchable.Contains(profile.IndexId))
            .Take(MaxCandidates - 1)
            .Select(profile => profile.IndexId)
            .ToHashSet();
        // The other core's servers fill what the limit leaves: the running core's come first.
        var currentCore = coreTypeOf(current);
        foreach (var profile in plain)
        {
            if (others.Count >= MaxCandidates - 1)
            {
                break;
            }
            if (profile.IndexId != current.IndexId && !switchable.Contains(profile.IndexId)
                && IsOtherCoreCandidate(profile, currentCore, coreTypeOf))
            {
                others.Add(profile.IndexId);
            }
        }
        // The subscription's order, with the server in use wherever it stands in it.
        return plain.Where(profile => profile.IndexId == current.IndexId || others.Contains(profile.IndexId)).ToList();
    }

    /// <summary>
    /// The candidates a move reaches only by restarting the core: those another core than the
    /// server in use runs. Empty when <paramref name="current"/> is not known.
    /// </summary>
    public static HashSet<string> OtherCoreIds(IEnumerable<ProfileItem> candidates, ProfileItem? current,
        Func<ProfileItem, ECoreType> coreTypeOf)
    {
        if (current is null)
        {
            return [];
        }
        var currentCore = coreTypeOf(current);
        return candidates
            .Where(profile => profile.IndexId != current.IndexId && coreTypeOf(profile) != currentCore)
            .Select(profile => profile.IndexId)
            .ToHashSet();
    }

    /// <summary>
    /// A server only the other of the two cores runs: a full reload starts that core for it, as a
    /// manual pick of the server does. Only Xray and sing-box take part, and only for what the
    /// config generators accept.
    /// </summary>
    private static bool IsOtherCoreCandidate(ProfileItem profile, ECoreType currentCore,
        Func<ProfileItem, ECoreType> coreTypeOf)
    {
        var core = coreTypeOf(profile);
        return currentCore is ECoreType.Xray or ECoreType.sing_box
            && core is ECoreType.Xray or ECoreType.sing_box
            && core != currentCore
            && ServerSwitchCandidates.CoreCanRun(core, profile);
    }

    /// <summary>
    /// What to do after a round.
    /// </summary>
    /// <param name="currentId">The server in use.</param>
    /// <param name="candidateIds">The servers measured, in the subscription's order (ties go to the earlier one).</param>
    /// <param name="delays">Measured delays in ms; missing, 0 or less is "did not answer".</param>
    /// <param name="gameRunning">A game is running: move only away from a server that does not answer.</param>
    /// <param name="firstRound">The first round after connecting, with the smaller margins.</param>
    /// <param name="otherCoreIds">
    /// The candidates on the other core (<see cref="OtherCoreIds"/>): a move to one restarts the
    /// core, so they count only when the server in use does not answer and no server of the
    /// running core does either. Then the fastest of them that answers is a move away from a
    /// dead server (<see cref="ESvoRayAutoReason.CurrentDead"/>, with all its rules in
    /// <see cref="MayMove"/>). They are never a move for speed.
    /// </param>
    public static SvoRayAutoChoice Decide(string? currentId, IReadOnlyList<string> candidateIds,
        IReadOnlyDictionary<string, int> delays, bool gameRunning, bool firstRound,
        IReadOnlySet<string>? otherCoreIds = null)
    {
        if (otherCoreIds is not { Count: > 0 })
        {
            return DecideWithin(currentId, candidateIds, delays, gameRunning, firstRound);
        }

        var sameCore = candidateIds.Where(id => id == currentId || !otherCoreIds.Contains(id)).ToList();
        var choice = DecideWithin(currentId, sameCore, delays, gameRunning, firstRound);
        if (choice.Decision != ESvoRayAutoDecision.NoneAnswers)
        {
            return choice;
        }
        var fallback = candidateIds
            .Select((id, order) => (Id: id, Order: order, Delay: delays.TryGetValue(id, out var delay) ? delay : -1))
            .Where(t => t.Id != currentId && otherCoreIds.Contains(t.Id) && t.Delay > 0)
            .OrderBy(t => t.Delay)
            .ThenBy(t => t.Order)
            .FirstOrDefault();
        return fallback.Id is null
            ? choice
            : new(ESvoRayAutoDecision.Switch, fallback.Id, fallback.Delay, choice.CurrentDelay, ESvoRayAutoReason.CurrentDead);
    }

    private static SvoRayAutoChoice DecideWithin(string? currentId, IReadOnlyList<string> candidateIds,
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

        if (!currentKnown)
        {
            return new(ESvoRayAutoDecision.Keep, currentId, currentDelay, currentDelay, ESvoRayAutoReason.NotTakingPart);
        }
        if (best.Id is null)
        {
            return new(ESvoRayAutoDecision.NoneAnswers, currentId, currentDelay, currentDelay, ESvoRayAutoReason.NoneAnswers);
        }
        if (best.Id == currentId)
        {
            return new(ESvoRayAutoDecision.Keep, currentId, currentDelay, currentDelay, ESvoRayAutoReason.AlreadyFastest);
        }

        // Not answering: any server that answers is better.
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
    /// What a change of the selected row in a server selector (the home screen's list, the
    /// tray's) asks for: nothing while the list only shows what is in use
    /// (<paramref name="showingSelection"/>) or for a row without an ID; the subscription's
    /// automatic choice for an "Auto" row; that server for any other row - a manual choice.
    /// </summary>
    public static (ESvoRaySelectionIntent Intent, string Id) IntentOf(string? rowId, bool showingSelection)
    {
        if (showingSelection || rowId.IsNullOrEmpty())
        {
            return (ESvoRaySelectionIntent.None, string.Empty);
        }
        return TryParseRowId(rowId, out var subId)
            ? (ESvoRaySelectionIntent.Auto, subId)
            : (ESvoRaySelectionIntent.Server, rowId!);
    }

    /// <summary>
    /// Whether picking <paramref name="picked"/> turns its subscription's automatic choice off: a
    /// pick that is not the automatic choice's own move, of a server of a subscription with the
    /// choice on - also the server already in use, which is how the user keeps it.
    /// </summary>
    public static bool ManualChoiceTurnsOff(ProfileItem? picked, SubItem? sub, bool automatic)
    {
        return !automatic
            && picked is not null
            && picked.Subid.IsNotEmpty()
            && sub is { AutoFastest: true }
            && sub.Id == picked.Subid;
    }

    /// <summary>
    /// The user picked server <paramref name="indexId"/> by hand. If its subscription chose its
    /// fastest server by itself, it stops doing so - the user wants this one - and the
    /// subscription's label is returned for the notice; otherwise null.
    /// </summary>
    public static async Task<string?> TurnOffForManualChoiceAsync(string indexId)
    {
        var profile = await AppManager.Instance.GetProfileItem(indexId);
        var sub = profile?.Subid.IsNotEmpty() == true ? await AppManager.Instance.GetSubItem(profile.Subid) : null;
        if (!ManualChoiceTurnsOff(profile, sub, automatic: false) || !await SetEnabledAsync(sub!.Id, false))
        {
            return null;
        }
        Logging.SaveLog("SvoRay auto server: auto turned off: manual choice");
        return SvoRaySubscriptionLabel.For(sub);
    }
}
