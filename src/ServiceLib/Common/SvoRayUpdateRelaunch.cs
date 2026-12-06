namespace ServiceLib.Common;

/// <summary>
/// Written into the config right before SvoRay hands over to its installer, and read once by the
/// next start: what the app looked like when it went away, so the start after the update can tell
/// whether the update took and put things back as they were.
/// </summary>
[Serializable]
public sealed class SvoRayUpdateRelaunchMarker
{
    /// <summary>The version being installed, "X.Y.Z".</summary>
    public string? Version { get; set; }

    /// <summary>Unix time the installer was started.</summary>
    public long At { get; set; }

    /// <summary>The window was in the tray (or minimised): the new start stays there too.</summary>
    public bool Hidden { get; set; }

    /// <summary>The VPN was on (TUN or proxy, whichever <see cref="Mode"/> says).</summary>
    public bool Connected { get; set; }

    public ESvoRayMode Mode { get; set; }

    /// <summary>Started by the week-old fallback (<see cref="SvoRayAutoInstall"/>), not by a click.</summary>
    public bool Automatic { get; set; }
}

public enum ESvoRayRelaunchOutcome
{
    /// <summary>An ordinary start: no update was being installed.</summary>
    None,

    /// <summary>The running build is the version that was being installed, or newer.</summary>
    Updated,

    /// <summary>The installer ran and this is still the older build: the install failed.</summary>
    NotUpdated,
}

/// <summary>What the first start after an update hand-over does.</summary>
/// <param name="StartHidden">Start in the tray, as the window was before.</param>
/// <param name="Reconnect">
/// The VPN was on but the saved switches no longer say so: turn it on. Normally the switches
/// survive the update in the config and the start brings the connection back on its own (the
/// same path as any start with a kept connection); this is the safety net for when they did not.
/// </param>
public sealed record SvoRayRelaunchPlan(ESvoRayRelaunchOutcome Outcome, bool StartHidden, bool Reconnect, Version? Target);

/// <summary>
/// The hand-over to the installer and the start after it. The connection itself is kept in the
/// config (the TUN switch, or the system proxy switch in proxy mode) and is not changed by the
/// update: the app is stopped, not disconnected. The marker adds what the config does not hold.
/// </summary>
public static class SvoRayUpdateRelaunch
{
    /// <summary>A marker older than this is from an update that ended long ago, not from this start.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);

    public static SvoRayUpdateRelaunchMarker CreateMarker(Version target, DateTimeOffset now, bool hidden, bool connected,
        ESvoRayMode mode, bool automatic)
    {
        return new SvoRayUpdateRelaunchMarker
        {
            Version = SvoRayAppUpdate.Normalize(target).ToString(3),
            At = now.ToUnixTimeSeconds(),
            Hidden = hidden,
            Connected = connected,
            Mode = mode,
            Automatic = automatic,
        };
    }

    /// <summary>
    /// What this start does about a marker the last session left. The outcome is reported however
    /// late the start comes (after a failed install nothing starts SvoRay again until the user or
    /// the logon task does, as with the update by click). The tray and the reconnect apply only to
    /// the start the installer makes right after a successful install, within <see cref="MaxAge"/>.
    /// </summary>
    public static SvoRayRelaunchPlan Plan(SvoRayUpdateRelaunchMarker? marker, Version current, DateTimeOffset now,
        bool connectionRequested, ESvoRayMode mode)
    {
        if (marker is null || SvoRayAppUpdate.ParseVersion(marker.Version) is not { } target)
        {
            return new SvoRayRelaunchPlan(ESvoRayRelaunchOutcome.None, false, false, null);
        }

        var updated = SvoRayAppUpdate.Normalize(current) >= target;
        var outcome = updated ? ESvoRayRelaunchOutcome.Updated : ESvoRayRelaunchOutcome.NotUpdated;
        var age = now.ToUnixTimeSeconds() - marker.At;
        // A note from the future, or from long ago, does not say how this start should look.
        var fresh = age >= 0 && age <= (long)MaxAge.TotalSeconds;
        // Only the installer starts the new build right away; an old build started after a failed
        // install was started by the user or at logon, and shows itself as such a start always does.
        var byInstaller = fresh && updated;
        return new SvoRayRelaunchPlan(outcome,
            StartHidden: byInstaller && marker.Hidden,
            // Only in the mode the connection was made in: a different mode means the user has
            // changed it since, and their choice stands.
            Reconnect: byInstaller && marker.Connected && !connectionRequested && marker.Mode == mode,
            target);
    }
}
