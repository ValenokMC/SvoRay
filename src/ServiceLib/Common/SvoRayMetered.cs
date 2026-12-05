namespace ServiceLib.Common;

/// <summary>
/// Metered connections (a phone's hotspot, a capped mobile plan): what runs by itself in the
/// background - the servers' speed rounds, subscription refreshes, release checks, geo files -
/// is slowed down or skipped there. What the user starts by hand works as usual.
/// </summary>
public static class SvoRayMetered
{
    /// <summary>How many times longer the background intervals become on a metered connection.</summary>
    public const int IntervalFactor = 4;

    /// <summary>The kinds of cost Windows reports (NetworkCostType).</summary>
    private const int CostFixed = 2;

    private const int CostVariable = 3;

    /// <summary>
    /// Asks the system whether the connection in use is metered. Set once by the app (Windows'
    /// connection profile lives in the desktop project); false until then and on any failure.
    /// </summary>
    public static Func<bool> Provider { get; set; } = () => false;

    /// <summary>Whether the connection in use is metered now; a failing provider means "no".</summary>
    public static bool IsMetered
    {
        get
        {
            try
            {
                return Provider();
            }
            catch (Exception ex)
            {
                Logging.SaveLog($"SvoRay metered check failed: {ex.GetType().Name}");
                return false;
            }
        }
    }

    /// <summary>
    /// Whether a connection cost is a metered one: a plan with a data limit (fixed) or paid per use
    /// (variable), one that went over its limit, or roaming.
    /// </summary>
    public static bool IsMeteredCost(int costType, bool overDataLimit, bool roaming) =>
        costType is CostFixed or CostVariable || overDataLimit || roaming;

    /// <summary><paramref name="interval"/> made longer for a metered connection.</summary>
    public static TimeSpan Stretch(TimeSpan interval, bool metered) =>
        metered ? interval * IntervalFactor : interval;

    /// <summary>The same in seconds.</summary>
    public static long Stretch(long seconds, bool metered) =>
        metered ? seconds * IntervalFactor : seconds;
}
