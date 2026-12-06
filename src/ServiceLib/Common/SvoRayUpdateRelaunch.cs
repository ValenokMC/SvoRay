using System.Globalization;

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
    /// <summary>An ordinary start: no update was being installed, or that was long ago.</summary>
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
    /// <summary>
    /// The argument the update watcher (<see cref="SvoRayUpdateWatcher"/>) starts SvoRay with when
    /// the installer did not: "--update-exit=&lt;the installer's exit code&gt;".
    /// </summary>
    public const string InstallerExitArg = "--update-exit=";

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
    /// What this start does about a marker the last session left. <paramref name="installerExit"/>
    /// is the exit code the watcher passed (it starts SvoRay only when the installer did not).
    /// </summary>
    public static SvoRayRelaunchPlan Plan(SvoRayUpdateRelaunchMarker? marker, Version current, DateTimeOffset now,
        bool connectionRequested, ESvoRayMode mode, int? installerExit)
    {
        var none = new SvoRayRelaunchPlan(ESvoRayRelaunchOutcome.None, false, false, null);
        if (marker is null || SvoRayAppUpdate.ParseVersion(marker.Version) is not { } target)
        {
            return none;
        }
        var age = now.ToUnixTimeSeconds() - marker.At;
        if (age < 0 || age > (long)MaxAge.TotalSeconds)
        {
            return none;
        }

        var updated = SvoRayAppUpdate.Normalize(current) >= target;
        // Started by the installer (it runs the new build, so the version says it) or by the
        // watcher (it passes the exit code). A user who starts an old build by hand after a failed
        // install gets the window, as always.
        var byUpdate = updated || installerExit is not null;
        return new SvoRayRelaunchPlan(
            updated ? ESvoRayRelaunchOutcome.Updated : ESvoRayRelaunchOutcome.NotUpdated,
            StartHidden: marker.Hidden && byUpdate,
            // Only in the mode the connection was made in: a different mode means the user has
            // changed it since, and their choice stands.
            Reconnect: marker.Connected && !connectionRequested && marker.Mode == mode,
            target);
    }

    /// <summary>The installer's exit code from the command line, or null when it is not there or not a number.</summary>
    public static int? ParseInstallerExit(IEnumerable<string>? args)
    {
        foreach (var arg in args ?? [])
        {
            if (arg.StartsWith(InstallerExitArg, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(arg.AsSpan(InstallerExitArg.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
            {
                return code;
            }
        }
        return null;
    }
}
