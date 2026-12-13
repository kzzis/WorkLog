namespace WorkLog.Features.ActivityTracking;

/// <summary>
/// Turns periodic samples into non-overlapping segments and saves every change immediately.
/// Each tick's elapsed time (since the previous tick) is credited to the state seen on that tick.
/// Durations are accumulated from the monotonic clock; wall-clock time only places the segment start.
/// </summary>
public sealed class ActivityTracker(
    IWindowProbe probe, IClock clock, ISegmentStore store, Func<TrackingOptions> options, TimeZoneInfo? timeZone = null)
{
    public const string IdleName = "(idle)";
    public const string UnknownName = "(unknown)";
    private const int MaxChain = 500;

    private readonly TimeZoneInfo _tz = timeZone ?? TimeZoneInfo.Local;

    /// <summary>Elapsed time above this is a sampling gap (sleep, stall, clock jump) and is not counted.</summary>
    public TimeSpan MaxGap { get; init; } = TimeSpan.FromSeconds(15);

    // Contiguous segments since the last gap; needed to push an idle start back over earlier segments.
    private readonly List<Open> _chain = [];
    private bool _hasLast;
    private long _lastMono;
    private DateTimeOffset _lastUtc;

    private sealed class Open(long id, DateTimeOffset start, long durMs, ActivityState state, string process, string title)
    {
        public long Id = id;
        public DateTimeOffset Start = start;
        public long DurMs = durMs;
        public ActivityState State = state;
        public string Process = process;
        public string Title = title;
        public DateTimeOffset End => Start.AddMilliseconds(DurMs);
        public ActivitySegment ToSegment() => new(Id, Start, End, Process, Title, State);
        public bool Matches(ActivityState s, string p, string t) => State == s && Process == p && Title == t;
    }

    /// <summary>Closes the current run (stop, lock, logoff, sleep). Everything is already saved.</summary>
    public void Break()
    {
        _chain.Clear();
        _hasLast = false;
    }

    public void Tick()
    {
        var utc = clock.UtcNow;
        var mono = clock.MonotonicMs;
        var (state, process, title, idleMs) = Observe(options());

        long delta = 0;
        if (_hasLast)
        {
            delta = mono - _lastMono;
            var wallDelta = (long)(utc - _lastUtc).TotalMilliseconds;
            var max = (long)MaxGap.TotalMilliseconds;
            if (delta < 0 || delta > max || Math.Abs(wallDelta - delta) > max)
            {
                _chain.Clear(); // gap: do not extend the previous state
                delta = 0;
            }
        }
        (_hasLast, _lastMono, _lastUtc) = (true, mono, utc);

        if (_chain.Count == 0)
        {
            Begin(state, process, title, utc, 0);
        }
        else
        {
            var cur = _chain[^1];
            if (cur.Matches(state, process, title))
            {
                cur.DurMs += delta;
                store.Update(cur.ToSegment());
            }
            else if (state == ActivityState.Idle)
            {
                // Input stopped idleMs ago: take that time back from the preceding input-driven segments.
                var remaining = Math.Max(0, idleMs - delta);
                var start = cur.End;
                long taken = 0;
                for (var i = _chain.Count - 1; i >= 0 && remaining > 0; i--)
                {
                    var s = _chain[i];
                    if (s.State is not (ActivityState.Active or ActivityState.Excluded)) break;
                    var cut = Math.Min(s.DurMs, remaining);
                    s.DurMs -= cut;
                    remaining -= cut;
                    taken += cut;
                    start = s.End;
                    if (s.DurMs == 0) { store.Delete(s.Id); _chain.RemoveAt(i); }
                    else store.Update(s.ToSegment());
                }
                Begin(state, process, title, start, taken + delta);
            }
            else
            {
                Begin(state, process, title, cur.End, delta);
            }
        }
        SplitAtLocalMidnight();
    }

    private (ActivityState State, string Process, string Title, long IdleMs) Observe(TrackingOptions opt)
    {
        var window = probe.GetForegroundWindow();
        var idle = probe.GetIdleTime();
        if (window is null || idle is null) return (ActivityState.Unknown, UnknownName, "", 0);
        if (idle >= opt.IdleThreshold) return (ActivityState.Idle, IdleName, "", (long)idle.Value.TotalMilliseconds);
        if (opt.IsExcluded(window.ProcessName)) return (ActivityState.Excluded, window.ProcessName, "", 0);
        return (ActivityState.Active, window.ProcessName, opt.CaptureTitles ? window.Title : "", 0);
    }

    private void Begin(ActivityState state, string process, string title, DateTimeOffset start, long durMs)
    {
        var o = new Open(0, start, durMs, state, process, title);
        o.Id = store.Insert(o.ToSegment());
        _chain.Add(o);
        if (_chain.Count > MaxChain) _chain.RemoveRange(0, _chain.Count - MaxChain);
    }

    private void SplitAtLocalMidnight()
    {
        while (true)
        {
            var cur = _chain[^1];
            var boundary = TimeUtil.LocalDayStartUtc(TimeUtil.LocalDay(cur.Start, _tz).AddDays(1), _tz);
            if (cur.End <= boundary) return;
            var rest = (long)(cur.End - boundary).TotalMilliseconds;
            cur.DurMs -= rest;
            store.Update(cur.ToSegment());
            Begin(cur.State, cur.Process, cur.Title, boundary, rest);
        }
    }
}
