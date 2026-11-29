namespace ServiceLib.Common;

/// <summary>
/// The core log's latest lines, kept for as long as the app runs, whether or not a page shows
/// them. v2rayN's MsgView received the lines only while it was on screen, so SvoRay's Log page,
/// which is hidden most of the time, showed only what arrived during its last visit. The page now
/// reads from here: on showing it takes what it has not seen yet, and drawing stays its own job.
/// Lines are kept as the core wrote them (full date, all digits); <see cref="SvoRayLogLine"/> makes
/// the short form the page shows, and copying takes these.
/// </summary>
/// <remarks>
/// Every line gets a sequence number. A reader keeps the number it should read next and asks for
/// everything from there; when the lines it missed have already dropped out of the buffer, the
/// read says so (<see cref="SvoRayLogRead.Reset"/>) and holds all the buffer has, to show instead.
/// Thread-safe: the lines arrive on the core's threads, the page reads on the UI thread.
/// </remarks>
public sealed class SvoRayLogBuffer
{
    /// <summary>About twice the lines v2rayN's log box held before it started over (500).</summary>
    public const int DefaultCapacity = 1000;

    private readonly object _gate = new();
    private readonly string[] _lines;
    private long _start;
    private long _end;

    public SvoRayLogBuffer(int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _lines = new string[capacity];
    }

    public int Capacity => _lines.Length;

    /// <summary>The sequence number the next line will get: a reader that has read up to here is up to date.</summary>
    public long End
    {
        get
        {
            lock (_gate)
            {
                return _end;
            }
        }
    }

    /// <summary>How many lines the buffer holds now.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return (int)(_end - _start);
            }
        }
    }

    /// <summary>Adds a message from the core, one line or several; past the capacity the oldest lines go.</summary>
    public void Append(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var lines = text.Split('\n');
        // A message ends with its line break; the empty piece after it is not a line.
        var count = lines[^1].Length == 0 ? lines.Length - 1 : lines.Length;
        lock (_gate)
        {
            for (var i = 0; i < count; i++)
            {
                _lines[(int)(_end % _lines.Length)] = lines[i].TrimEnd('\r');
                _end++;
            }
            _start = Math.Max(_start, _end - _lines.Length);
        }
    }

    /// <summary>
    /// Forgets every line held; sequence numbers go on from where they were. Returns the number
    /// to read from next, taken under the same lock: a line that comes right after the clear is
    /// read, not skipped.
    /// </summary>
    public long Clear()
    {
        lock (_gate)
        {
            Array.Clear(_lines);
            _start = _end;
            return _end;
        }
    }

    /// <summary>
    /// The lines from sequence number <paramref name="from"/> on. When some of them are gone (or
    /// <paramref name="from"/> is not one this buffer gave out), the read is a reset holding every
    /// line the buffer has.
    /// </summary>
    public SvoRayLogRead ReadFrom(long from)
    {
        lock (_gate)
        {
            var reset = from < _start || from > _end;
            var first = reset ? _start : from;
            var lines = new string[_end - first];
            for (var seq = first; seq < _end; seq++)
            {
                lines[seq - first] = _lines[(int)(seq % _lines.Length)];
            }
            return new SvoRayLogRead(lines, _end, reset);
        }
    }

    /// <summary>Every line the buffer has, as a reset: for a reader that starts over.</summary>
    public SvoRayLogRead ReadAll() => ReadFrom(-1);
}

/// <summary>
/// What a read of <see cref="SvoRayLogBuffer"/> gave: the lines (without line breaks), the
/// sequence number to read from next time, and whether the lines replace what the reader shows
/// (<paramref name="Reset"/>) rather than following it.
/// </summary>
public readonly record struct SvoRayLogRead(IReadOnlyList<string> Lines, long Next, bool Reset)
{
    public int Count => Lines.Count;

    /// <summary>The lines as one text, each ending with a line break.</summary>
    public string Text => string.Concat(Lines.Select(line => line + Environment.NewLine));
}
