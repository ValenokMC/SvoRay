namespace ServiceLib.Handler;

/// <summary>What the kill switch is doing for the connection the user wants.</summary>
public enum ESvoRayKillSwitchHealth
{
    /// <summary>Not wanted (switched off, or no connection is wanted): no filters.</summary>
    Off,

    /// <summary>Wanted, and the latest filters are in place.</summary>
    Protecting,

    /// <summary>
    /// Wanted, but no filters are in place at all: if the tunnel drops, programs go out directly.
    /// </summary>
    Failed,

    /// <summary>
    /// Wanted; older filters stay in place, so nothing leaks, but the latest set (a new tunnel
    /// adapter, a new server address) could not be applied, and the VPN may have no internet.
    /// </summary>
    Stale,
}

/// <summary>Who starts a connection, which decides what happens when the kill switch cannot go up.</summary>
public enum ESvoRayConnectStart
{
    /// <summary>The power button or the tray menu: the user is there to read an error and choose.</summary>
    User,

    /// <summary>The user chose "connect without Kill Switch" after it failed.</summary>
    UserWithoutKillSwitch,

    /// <summary>
    /// Nobody is watching (logon autostart, a reconnect after a network or mode change). Refusing
    /// here would leave every program going out directly with nobody told; the tunnel at least
    /// carries the traffic while the error is shown and the filters are retried.
    /// </summary>
    Unattended,
}

/// <summary>The kill switch state the window keeps between updates.</summary>
/// <param name="Health">What the kill switch is doing now.</param>
/// <param name="Failures">Failed attempts in a row since the last success.</param>
/// <param name="Reported">Whether the current failure has already been shown to the user.</param>
public readonly record struct SvoRayKillSwitchState(ESvoRayKillSwitchHealth Health, int Failures, bool Reported)
{
    public static SvoRayKillSwitchState Initial => new(ESvoRayKillSwitchHealth.Off, 0, false);

    /// <summary>True while the user is not getting the protection they switched on.</summary>
    public bool IsProblem => Health is ESvoRayKillSwitchHealth.Failed or ESvoRayKillSwitchHealth.Stale;
}

/// <summary>The outcome of one kill switch update.</summary>
/// <param name="State">The state to keep for the next update.</param>
/// <param name="Report">Show the error now (once per failure, in the window and in the tray).</param>
/// <param name="Recovered">A failure the user was told about is over: say that it works again.</param>
public readonly record struct SvoRayKillSwitchStep(SvoRayKillSwitchState State, bool Report, bool Recovered);

/// <summary>
/// The decisions around the kill switch, kept apart from the window and from WFP so they can be
/// tested: what a result of <see cref="SvoRayKillSwitch.Engage"/> means for the user, when it is
/// worth telling them, and whether a connection may start. The rule they all follow: when the
/// kill switch is wanted and is not working, the user is told; it never ends in a quiet "VPN on".
/// </summary>
public static class SvoRayKillSwitchGuard
{
    /// <summary>
    /// Failed timer updates in a row before a <see cref="ESvoRayKillSwitchHealth.Stale"/> kill
    /// switch is reported. A new tunnel adapter can take a tick or two to settle, and the old
    /// filters keep everything blocked meanwhile, so a single miss is not worth a message.
    /// </summary>
    public const int StaleFailuresBeforeReport = 3;

    /// <summary>
    /// Folds one update into the state: whether the kill switch is wanted, and when it is, what
    /// the attempt to put it up returned.
    /// </summary>
    /// <param name="previous">The state after the last update.</param>
    /// <param name="wanted">The kill switch is on and a connection is wanted.</param>
    /// <param name="applied">What <see cref="SvoRayKillSwitch.Engage"/> returned; ignored when not wanted.</param>
    /// <param name="engaged">Whether any filters are in place after the attempt.</param>
    public static SvoRayKillSwitchStep Next(SvoRayKillSwitchState previous, bool wanted, bool applied, bool engaged)
    {
        if (!wanted)
        {
            return new(SvoRayKillSwitchState.Initial, false, false);
        }

        if (applied)
        {
            return new(new(ESvoRayKillSwitchHealth.Protecting, 0, false), false, previous.IsProblem && previous.Reported);
        }

        var failures = previous.IsProblem ? previous.Failures + 1 : 1;
        var health = engaged ? ESvoRayKillSwitchHealth.Stale : ESvoRayKillSwitchHealth.Failed;
        // Without any filters a dropped tunnel leaks right away, so that is said at once. With
        // the old filters still up nothing leaks, and a few ticks may sort it out on their own.
        var due = health == ESvoRayKillSwitchHealth.Failed || failures >= StaleFailuresBeforeReport;
        var report = due && !previous.Reported;
        return new(new(health, failures, previous.Reported || report), report, false);
    }

    /// <summary>
    /// Marks a failure, the current one or the next, as known to the user, so it is not shown
    /// again: they have just seen it and chosen to connect without the kill switch. The mark on
    /// screen stays, and a later recovery is still announced.
    /// </summary>
    public static SvoRayKillSwitchState Acknowledge(SvoRayKillSwitchState state)
        => state with { Reported = true };

    /// <summary>
    /// Whether a connection may start. With the kill switch on and no filters in place, a user
    /// who is there gets an error and the choice to connect without it, rather than a VPN that
    /// looks protected and is not. Unattended starts go ahead (see <see cref="ESvoRayConnectStart.Unattended"/>)
    /// and rely on the reported error.
    /// </summary>
    public static bool MayConnect(bool killSwitchOn, bool engaged, ESvoRayConnectStart start)
        => !killSwitchOn || engaged || start != ESvoRayConnectStart.User;
}
