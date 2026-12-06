namespace ServiceLib.Common;

/// <summary>Where the fallback install of a long-ignored update stands.</summary>
public enum ESvoRayAutoInstallStep
{
    /// <summary>"Install updates automatically if not installed within a week" is off: buttons only.</summary>
    Off,

    /// <summary>No newer release has been offered, or the one offered is installed.</summary>
    NothingPending,

    /// <summary>Offered less than <see cref="SvoRayAutoInstall.GracePeriod"/> ago: the user decides.</summary>
    NotYet,

    /// <summary>The install of this version failed <see cref="SvoRayAutoInstall.MaxAttempts"/> times: buttons only.</summary>
    GivenUp,

    /// <summary>Due, but a game is running. Never overridden.</summary>
    WaitForGame,

    /// <summary>Due, but SvoRay is connecting or already busy with an update.</summary>
    WaitWhileBusy,

    /// <summary>Due, but the user is at the computer and the extra day of grace is not over.</summary>
    WaitForIdle,

    /// <summary>Install now.</summary>
    Install,
}

/// <summary>What the window sees at the moment the fallback install is considered.</summary>
/// <param name="GameRunning">A game is running (<see cref="SvoRayRunningGames"/>).</param>
/// <param name="Idle">Time since the last keyboard or mouse input in the session.</param>
/// <param name="InTray">SvoRay's window is hidden in the tray or minimised.</param>
/// <param name="Busy">A connection is being made, or an update is being downloaded or offered.</param>
public sealed record SvoRayAutoInstallSituation(bool GameRunning, TimeSpan Idle, bool InTray, bool Busy);

/// <summary>
/// The fallback for an update the user keeps putting off. Updates are offered as always (the
/// window, the tray notification, the App page) and installed with a click. Only when a newer
/// release has been offered and is still not installed <see cref="GracePeriod"/> after it was
/// FIRST offered does SvoRay install it by itself, at a safe moment: never during a game,
/// preferably when nobody is at the computer or SvoRay sits in the tray, and in any case within
/// <see cref="IdleWait"/> after the week is over. The installer is downloaded and checked exactly
/// as for a click (<see cref="SvoRayUpdateService.DownloadAsync"/>). All decisions are
/// here so the tests cover them.
/// </summary>
public static class SvoRayAutoInstall
{
    /// <summary>How long an offered update is left to the user before SvoRay installs it itself.</summary>
    public static readonly TimeSpan GracePeriod = TimeSpan.FromDays(7);

    /// <summary>No input for this long, with the window on screen: nobody is there.</summary>
    public static readonly TimeSpan IdleThreshold = TimeSpan.FromMinutes(10);

    /// <summary>No input for this long, with SvoRay in the tray: not typing or playing right now.</summary>
    public static readonly TimeSpan TrayIdleThreshold = TimeSpan.FromMinutes(2);

    /// <summary>
    /// After the grace period, how long an idle moment is waited for. Past it the update is
    /// installed even while the user is active (a short tray notice comes first), so it does
    /// happen within about a day. A running game still holds it back.
    /// </summary>
    public static readonly TimeSpan IdleWait = TimeSpan.FromDays(1);

    /// <summary>Failed installs of one version before SvoRay leaves it to the buttons.</summary>
    public const int MaxAttempts = 3;

    /// <summary>How often the window looks for the safe moment while an install is due.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Remembers when an update was first put in front of the user. The clock is kept while an
    /// earlier offered version is still not installed - a "Later" or a newer release found
    /// meanwhile does not restart it - and starts again only once the running build has caught up.
    /// </summary>
    public static void NoteOffered(SvoRayItem item, Version offered, Version current, DateTimeOffset now)
    {
        var running = SvoRayAppUpdate.Normalize(current);
        if (SvoRayAppUpdate.Normalize(offered) <= running)
        {
            return;
        }

        var nowSeconds = now.ToUnixTimeSeconds();
        if (SvoRayAppUpdate.ParseVersion(item.UpdateFirstOfferedVersion) is { } pending && pending > running
            && item.UpdateFirstOfferedAt > 0)
        {
            // A stamp in the future comes from a clock that was wrong: start from now rather than
            // install at once (or never).
            if (item.UpdateFirstOfferedAt > nowSeconds)
            {
                item.UpdateFirstOfferedAt = nowSeconds;
            }
            return;
        }

        item.UpdateFirstOfferedVersion = SvoRayAppUpdate.Normalize(offered).ToString(3);
        item.UpdateFirstOfferedAt = nowSeconds;
    }

    /// <summary>When the grace period of the earliest offered update still not installed ends; null when none is pending.</summary>
    public static DateTimeOffset? DueAt(SvoRayItem item, Version current)
    {
        if (SvoRayAppUpdate.ParseVersion(item.UpdateFirstOfferedVersion) is not { } pending
            || pending <= SvoRayAppUpdate.Normalize(current)
            || item.UpdateFirstOfferedAt <= 0)
        {
            return null;
        }
        return DateTimeOffset.FromUnixTimeSeconds(item.UpdateFirstOfferedAt) + GracePeriod;
    }

    /// <summary>
    /// Whether the fallback install is due for <paramref name="available"/> (the newest release
    /// known, which is what gets installed), not yet looking at the moment. <see cref="ESvoRayAutoInstallStep.Install"/>
    /// here means "due": download it and wait for a safe moment.
    /// </summary>
    public static ESvoRayAutoInstallStep CheckDue(SvoRayItem item, Version current, Version? available, DateTimeOffset now)
    {
        if (!item.AutoInstallUpdates)
        {
            return ESvoRayAutoInstallStep.Off;
        }
        if (available is null || SvoRayAppUpdate.Normalize(available) <= SvoRayAppUpdate.Normalize(current)
            || DueAt(item, current) is not { } due)
        {
            return ESvoRayAutoInstallStep.NothingPending;
        }
        if (now < due)
        {
            return ESvoRayAutoInstallStep.NotYet;
        }
        if (Attempts(item, available) >= MaxAttempts)
        {
            return ESvoRayAutoInstallStep.GivenUp;
        }
        return ESvoRayAutoInstallStep.Install;
    }

    /// <summary>The whole decision: due (<see cref="CheckDue"/>), and then whether now is a safe moment.</summary>
    public static ESvoRayAutoInstallStep Decide(SvoRayItem item, Version current, Version? available, DateTimeOffset now,
        SvoRayAutoInstallSituation situation)
    {
        var due = CheckDue(item, current, available, now);
        if (due != ESvoRayAutoInstallStep.Install)
        {
            return due;
        }
        if (situation.GameRunning)
        {
            return ESvoRayAutoInstallStep.WaitForGame;
        }
        if (situation.Busy)
        {
            return ESvoRayAutoInstallStep.WaitWhileBusy;
        }

        var idle = situation.Idle < TimeSpan.Zero ? TimeSpan.Zero : situation.Idle;
        if (idle >= IdleThreshold || (situation.InTray && idle >= TrayIdleThreshold))
        {
            return ESvoRayAutoInstallStep.Install;
        }
        var overdue = now - DueAt(item, current)!.Value;
        return overdue >= IdleWait ? ESvoRayAutoInstallStep.Install : ESvoRayAutoInstallStep.WaitForIdle;
    }

    /// <summary>How many fallback installs of <paramref name="version"/> were started.</summary>
    public static int Attempts(SvoRayItem item, Version version)
    {
        return SvoRayAppUpdate.ParseVersion(item.AutoInstallAttemptVersion) == SvoRayAppUpdate.Normalize(version)
            ? Math.Max(0, item.AutoInstallAttempts)
            : 0;
    }

    /// <summary>
    /// Counts a fallback install before the installer starts, so an install that fails (whatever
    /// way it fails) is counted and SvoRay stops after <see cref="MaxAttempts"/> rather than cutting
    /// the connection for a broken installer again and again.
    /// </summary>
    public static void RecordAttempt(SvoRayItem item, Version version)
    {
        var normalized = SvoRayAppUpdate.Normalize(version);
        item.AutoInstallAttempts = Attempts(item, normalized) + 1;
        item.AutoInstallAttemptVersion = normalized.ToString(3);
    }

    /// <summary>
    /// The time since the last input from the two tick counts GetLastInputInfo and GetTickCount
    /// give: both are milliseconds since boot in 32 bits, so the difference wraps after 49.7 days.
    /// </summary>
    public static TimeSpan IdleFrom(uint nowTicks, uint lastInputTicks)
    {
        return TimeSpan.FromMilliseconds(unchecked(nowTicks - lastInputTicks));
    }
}
