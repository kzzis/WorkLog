using WorkLog.Features.ActivityTracking;
using WorkLog.Infrastructure.Database;

namespace WorkLog.Tests;

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
    public long MonotonicMs { get; set; }

    public void Advance(TimeSpan t) { UtcNow += t; MonotonicMs += (long)t.TotalMilliseconds; }
    /// <summary>Moves only the wall clock (a clock change, or sleep that the monotonic clock ignores).</summary>
    public void Sleep(TimeSpan t) => UtcNow += t;
}

internal sealed class FakeProbe : IWindowProbe
{
    public WindowInfo? Window { get; set; } = new("EXCEL", "Book1.xlsx - Excel");
    public TimeSpan? Idle { get; set; } = TimeSpan.Zero;
    public WindowInfo? GetForegroundWindow() => Window;
    public TimeSpan? GetIdleTime() => Idle;
}

internal sealed class Rig
{
    public FakeClock Clock { get; } = new();
    public FakeProbe Probe { get; } = new();
    public ActivityRepository Repo { get; } = new(":memory:");
    public TrackingOptions Options { get; }
    public TimeZoneInfo Tz { get; }
    public ActivityTracker Tracker { get; }

    public Rig(TimeZoneInfo? tz = null, TrackingOptions? options = null)
    {
        Tz = tz ?? TimeZoneInfo.Utc;
        Options = options ?? new(TimeSpan.FromMinutes(5), true, []);
        Tracker = new ActivityTracker(Probe, Clock, Repo, () => Options, Tz);
    }

    /// <summary>Ticks every 5 s for the given duration.</summary>
    public void Run(TimeSpan total)
    {
        for (var t = TimeSpan.Zero; t < total; t += TimeSpan.FromSeconds(5))
        {
            Clock.Advance(TimeSpan.FromSeconds(5));
            Tracker.Tick();
        }
    }

    public IReadOnlyList<LogEntry> Day(int day = 10) => Repo.GetDay(new DateOnly(2026, 12, day), Tz);

    public long Seconds(ActivityState s, int day = 10) => Day(day).Where(e => e.State == s).Sum(e => e.Seconds);
}
