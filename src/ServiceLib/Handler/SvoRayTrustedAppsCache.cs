namespace ServiceLib.Handler;

/// <summary>
/// Remembers the programs the kill switch trusts until something in the bin folder changes.
/// Finding them lists the folder and checks every EXE's access rights; the kill switch asks every
/// two seconds, so without this the same work (and, for a folder with a copy of a core in it,
/// the same log line) repeated all day.
/// </summary>
internal sealed class SvoRayTrustedAppsCache
{
    private readonly Func<string> _signature;
    private readonly Func<List<string>, IReadOnlyList<string>> _scan;
    private readonly Func<DateTime> _now;
    private readonly TimeSpan _maxAge;
    private readonly Action<string> _log;
    private readonly Lock _lock = new();

    private string? _cachedSignature;
    private DateTime _cachedAt;
    private IReadOnlyList<string> _cached = [];
    private HashSet<string> _logged = [];

    /// <param name="signature">What tells that the folder changed (write times); cheap.</param>
    /// <param name="scan">The full search; adds a line to the list it is given for each condition worth a log line.</param>
    /// <param name="maxAge">
    /// The longest an answer is kept even when the signature is the same: a right changed on a
    /// file does not move a write time, and is noticed this late at worst.
    /// </param>
    public SvoRayTrustedAppsCache(
        Func<string> signature,
        Func<List<string>, IReadOnlyList<string>> scan,
        Func<DateTime> now,
        TimeSpan maxAge,
        Action<string> log)
    {
        _signature = signature;
        _scan = scan;
        _now = now;
        _maxAge = maxAge;
        _log = log;
    }

    public IReadOnlyList<string> Get()
    {
        lock (_lock)
        {
            var now = _now();
            string signature;
            try
            {
                signature = _signature();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                signature = "unreadable";
            }

            if (_cachedSignature == signature && now - _cachedAt < _maxAge)
            {
                return _cached;
            }

            var messages = new List<string>();
            _cached = _scan(messages);
            _cachedSignature = signature;
            _cachedAt = now;

            // A condition is reported when it appears, not on every look while it lasts; once it
            // is gone and comes back, it is reported again.
            var current = messages.ToHashSet();
            foreach (var message in messages.Distinct().Where(m => !_logged.Contains(m)))
            {
                _log(message);
            }
            _logged = current;
            return _cached;
        }
    }
}
