namespace ServiceLib.Services;

/// <summary>
/// When to start a core again after it exited on its own: pauses of 2, 5, 15 and 60 seconds
/// (the last one repeats), at most <see cref="MaxAttempts"/> attempts in
/// <see cref="Window"/>. A core that then stays up for <see cref="HealthyRun"/> starts the
/// count over. Pure: the caller hands in the time.
/// </summary>
public sealed class SvoRayCoreRestartPolicy
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan HealthyRun = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan[] _delays =
    [
        TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(60),
    ];

    private readonly List<DateTime> _attempts = [];

    public int Attempts => _attempts.Count;

    /// <summary>The pause before the next attempt, which is counted; null when the attempts of the window are used up.</summary>
    public TimeSpan? NextAttempt(DateTime now, SvoRayCoreExit cause = SvoRayCoreExit.Unknown)
    {
        if (cause == SvoRayCoreExit.WintunStuck)
        {
            return null;
        }

        _attempts.RemoveAll(t => now - t >= Window);
        if (_attempts.Count >= MaxAttempts)
        {
            return null;
        }
        var delay = _delays[Math.Min(_attempts.Count, _delays.Length - 1)];
        _attempts.Add(now);
        return delay;
    }

    /// <summary>The core has run for <paramref name="upFor"/> without a break: after a healthy run the count starts over.</summary>
    public void ReportRunning(TimeSpan upFor)
    {
        if (upFor >= HealthyRun)
        {
            _attempts.Clear();
        }
    }

    public void Reset() => _attempts.Clear();
}
