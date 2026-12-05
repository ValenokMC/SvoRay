using Windows.Networking.Connectivity;

namespace v2rayN.Manager;

/// <summary>
/// Tells <see cref="SvoRayMetered"/> what Windows says about the connection in use (the
/// "metered connection" switch of a Wi-Fi network, which a phone's hotspot sets by itself).
/// </summary>
internal static class SvoRayMeteredProvider
{
    /// <summary>The answer is kept this long: the callers ask every few seconds at most, and the system call is not free.</summary>
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    private static readonly Lock _lock = new();
    private static DateTime _readAt = DateTime.MinValue;
    private static bool _metered;

    public static void Install() => SvoRayMetered.Provider = Read;

    private static bool Read()
    {
        lock (_lock)
        {
            if (DateTime.UtcNow - _readAt < CacheFor)
            {
                return _metered;
            }
            _metered = ReadFromWindows();
            _readAt = DateTime.UtcNow;
            return _metered;
        }
    }

    private static bool ReadFromWindows()
    {
        // The connection profile API is Windows 10's; SvoRay needs 10 anyway, this is for the analyzer.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
        {
            return false;
        }
        try
        {
            var cost = NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost();
            return cost is not null
                && SvoRayMetered.IsMeteredCost((int)cost.NetworkCostType, cost.OverDataLimit, cost.Roaming);
        }
        catch (Exception ex)
        {
            // No profile (offline), or the API is not there: not metered, as before.
            Logging.SaveLog($"SvoRay metered: could not read the connection cost, {ex.GetType().Name}");
            return false;
        }
    }
}
