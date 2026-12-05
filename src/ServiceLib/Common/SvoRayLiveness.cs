using System.Runtime.InteropServices;

namespace ServiceLib.Common;

/// <summary>What the running connection looks like to the periodic liveness check.</summary>
public enum ESvoRayLivenessState
{
    /// <summary>Nothing checked yet, or not enough checks to say.</summary>
    Unknown,

    /// <summary>The last check went through.</summary>
    Alive,

    /// <summary>The last <see cref="SvoRayLiveness.FailuresForNoResponse"/> checks in a row failed.</summary>
    NoResponse,
}

/// <summary>What the home screen tells the user about a connection that does not answer.</summary>
public enum ESvoRayLivenessHint
{
    None,

    /// <summary>"No response from the server": reconnect or pick another server.</summary>
    NoResponse,

    /// <summary>
    /// The network looks like one with a sign-in page: it has a gateway, the check through the
    /// tunnel fails and Windows itself reports no internet.
    /// </summary>
    CaptivePortal,
}

/// <summary>
/// The state of the liveness check that runs while connected, whether or not the automatic choice
/// of a server is on. It only counts results and reports; it never decides to switch anything.
/// One instance per owner, no static state.
/// </summary>
public sealed class SvoRayLiveness
{
    /// <summary>How often the running connection is checked.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>Failed checks in a row after which the connection counts as not answering.</summary>
    public const int FailuresForNoResponse = 2;

    public int Failures { get; private set; }

    public ESvoRayLivenessState State { get; private set; } = ESvoRayLivenessState.Unknown;

    /// <summary>Records one check; returns whether <see cref="State"/> changed.</summary>
    public bool Record(bool answered)
    {
        var before = State;
        if (answered)
        {
            Failures = 0;
            State = ESvoRayLivenessState.Alive;
        }
        else
        {
            Failures = Failures == int.MaxValue ? Failures : Failures + 1;
            if (Failures >= FailuresForNoResponse)
            {
                State = ESvoRayLivenessState.NoResponse;
            }
        }
        return State != before;
    }

    /// <summary>Forgets everything: a new connection, or one that is gone.</summary>
    public void Reset()
    {
        Failures = 0;
        State = ESvoRayLivenessState.Unknown;
    }

    /// <summary>
    /// What to say. A captive portal is only suspected while nothing answers, the network has a
    /// gateway, and Windows says it has no internet (<paramref name="windowsHasInternet"/> false;
    /// null means unknown and never suspects one).
    /// </summary>
    public static ESvoRayLivenessHint HintFor(ESvoRayLivenessState state, bool hasGateway, bool? windowsHasInternet)
    {
        if (state != ESvoRayLivenessState.NoResponse)
        {
            return ESvoRayLivenessHint.None;
        }
        return hasGateway && windowsHasInternet == false
            ? ESvoRayLivenessHint.CaptivePortal
            : ESvoRayLivenessHint.NoResponse;
    }
}

/// <summary>
/// How often the heavier automatic probes (the rounds of the automatic server choice, which start
/// test cores) are repeated while they keep failing, and when they are not made at all.
/// </summary>
public static class SvoRayProbeBackoff
{
    /// <summary>The wait after the 1st, 2nd, 3rd, and every later failed probe.</summary>
    public static readonly TimeSpan[] Steps =
    [
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(4),
        TimeSpan.FromMinutes(8),
        TimeSpan.FromMinutes(15),
    ];

    /// <summary>The wait after <paramref name="failures"/> failed probes in a row; none before the first.</summary>
    public static TimeSpan DelayAfter(int failures)
    {
        return failures <= 0 ? TimeSpan.Zero : Steps[Math.Min(failures, Steps.Length) - 1];
    }

    /// <summary>
    /// Whether a probe may be made now. Never without a gateway: with no network there is
    /// nothing to learn from one.
    /// </summary>
    public static bool IsDue(int failures, DateTime? lastProbeUtc, DateTime nowUtc, bool hasGateway)
    {
        if (!hasGateway)
        {
            return false;
        }
        return lastProbeUtc is null || nowUtc - lastProbeUtc.Value >= DelayAfter(failures);
    }
}

/// <summary>Whether the network has a gateway, and what Windows thinks of its connectivity.</summary>
public static class SvoRayConnectivity
{
    /// <summary>Whether any adapter that is not a tunnel has a default gateway.</summary>
    public static bool HasGateway()
    {
        try
        {
            return SvoRayNetworkChange.ReadLocalAddresses().Any(a => a.HasGateway);
        }
        catch
        {
            // Unknown: do not stop probing because the adapters could not be read.
            return true;
        }
    }

    /// <summary>
    /// Windows' own view (the Network List Manager, the one behind the "no internet" tray icon):
    /// true or false, or null when it cannot be read.
    /// </summary>
    public static bool? WindowsHasInternet()
    {
        if (!Utils.IsWindows())
        {
            return null;
        }
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
            if (type is null || Activator.CreateInstance(type) is not { } manager)
            {
                return null;
            }
            try
            {
                return ((dynamic)manager).IsConnectedToInternet is bool connected ? connected : null;
            }
            finally
            {
                if (Marshal.IsComObject(manager))
                {
                    Marshal.ReleaseComObject(manager);
                }
            }
        }
        catch
        {
            return null;
        }
    }
}
