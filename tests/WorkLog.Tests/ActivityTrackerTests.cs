using WorkLog.Features.ActivityTracking;

namespace WorkLog.Tests;

public class ActivityTrackerTests
{
    private static TimeSpan Min(int m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void SameWindowIsOneSegment()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(1));
        var d = r.Day();
        Assert.Single(d);
        Assert.Equal(60, d[0].Seconds);
    }

    [Fact]
    public void WindowSwitchSplitsWithoutOverlap()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(1));
        r.Probe.Window = new("CHROME", "Docs");
        r.Run(Min(1));
        var d = r.Day();
        Assert.Equal(2, d.Count);
        Assert.Equal(d[0].End, d[1].Start);
        Assert.Equal(120, d.Sum(e => e.Seconds));
    }

    [Fact]
    public void IdleStartIsBackdatedToLastInput()
    {
        var r = new Rig();
        r.Tracker.Tick();
        // 10 min of work, then no input from minute 10 on; detected after 5 min of silence.
        r.Run(Min(10));
        for (var i = 0; i < 60; i++)
        {
            r.Clock.Advance(TimeSpan.FromSeconds(5));
            r.Probe.Idle = TimeSpan.FromSeconds(5 * (i + 1));
            r.Tracker.Tick();
        }
        Assert.Equal(600, r.Seconds(ActivityState.Active));
        Assert.Equal(300, r.Seconds(ActivityState.Idle));
    }

    [Fact]
    public void IdleBackdatingCrossesEarlierSegments()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(2));
        r.Probe.Window = new("TEAMS", "toast"); // focus changed by itself, no input
        r.Run(TimeSpan.FromSeconds(60));
        // 5 min without input is detected now: it reaches back over both earlier segments (3 min recorded)
        r.Clock.Advance(TimeSpan.FromSeconds(5));
        r.Probe.Idle = Min(5);
        r.Tracker.Tick();
        var total = r.Seconds(ActivityState.Active) + r.Seconds(ActivityState.Idle);
        Assert.Equal(185, total); // nothing lost, nothing double counted
        Assert.Equal(0, r.Seconds(ActivityState.Active)); // 5 min idle covers all earlier 3 min of recorded work
        Assert.Equal(185, r.Seconds(ActivityState.Idle));
    }

    [Fact]
    public void ReturnFromIdleStartsActiveSegment()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Probe.Idle = Min(6);
        r.Run(Min(1));
        r.Probe.Idle = TimeSpan.Zero;
        r.Run(Min(1));
        Assert.Equal(60, r.Seconds(ActivityState.Active));
        Assert.True(r.Seconds(ActivityState.Idle) >= 55);
        var d = r.Day();
        for (var i = 1; i < d.Count; i++) Assert.True(d[i].Start >= d[i - 1].End);
    }

    [Fact]
    public void SleepGapIsNotCounted()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(1));
        r.Clock.Advance(TimeSpan.FromHours(3)); // laptop slept
        r.Tracker.Tick();
        r.Run(Min(1));
        Assert.Equal(120, r.Seconds(ActivityState.Active));
        Assert.Equal(2, r.Day().Count);
    }

    [Fact]
    public void WallClockJumpIsNotCounted()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(1));
        r.Clock.Sleep(TimeSpan.FromHours(1)); // mono unchanged
        r.Clock.Advance(TimeSpan.FromSeconds(5));
        r.Tracker.Tick();
        Assert.Equal(60, r.Seconds(ActivityState.Active));
    }

    [Fact]
    public void ProbeFailureIsUnknownAndNeverExtendsPreviousState()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(1));
        r.Probe.Window = null;
        r.Run(Min(1));
        r.Probe.Window = new("EXCEL", "x");
        r.Run(Min(1));
        Assert.Equal(120, r.Seconds(ActivityState.Active));
        Assert.Equal(60, r.Seconds(ActivityState.Unknown));
    }

    [Fact]
    public void BreakClosesRunAndRestartDoesNotOverlap()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(1));
        r.Tracker.Break(); // lock / stop
        r.Clock.Advance(Min(10));
        r.Tracker.Tick();
        r.Run(Min(1));
        Assert.Equal(120, r.Seconds(ActivityState.Active));
        var d = r.Day();
        Assert.True(d[1].Start >= d[0].End);
    }

    [Fact]
    public void RestartAfterCrashContinuesFromStoredRows()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(1));
        var crashed = new ActivityTracker(r.Probe, r.Clock, r.Repo, () => r.Options, r.Tz); // new process, no memory
        r.Clock.Advance(Min(2));
        crashed.Tick();
        r.Clock.Advance(TimeSpan.FromSeconds(5));
        crashed.Tick();
        Assert.Equal(65, r.Seconds(ActivityState.Active));
    }

    [Fact]
    public void SegmentIsSplitAtLocalMidnight()
    {
        var r = new Rig();
        r.Clock.UtcNow = new DateTimeOffset(2026, 12, 10, 23, 59, 0, TimeSpan.Zero);
        r.Tracker.Tick();
        r.Run(Min(2));
        Assert.Equal(60, r.Seconds(ActivityState.Active, 10));
        Assert.Equal(60, r.Seconds(ActivityState.Active, 11));
    }

    [Fact]
    public void MidnightSplitUsesLocalTimeZone()
    {
        var jst = TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST");
        var r = new Rig(tz: jst);
        r.Clock.UtcNow = new DateTimeOffset(2026, 12, 10, 14, 59, 0, TimeSpan.Zero); // 23:59 JST
        r.Tracker.Tick();
        r.Run(Min(2));
        Assert.Equal(60, r.Seconds(ActivityState.Active, 10));
        Assert.Equal(60, r.Seconds(ActivityState.Active, 11));
    }

    [Fact]
    public void TitleIsNotStoredWhenCollectionIsOff()
    {
        var r = new Rig(options: new(TimeSpan.FromMinutes(5), false, []));
        r.Tracker.Tick();
        r.Run(Min(1));
        Assert.All(r.Day(), e => Assert.Equal("", e.Title));
    }

    [Fact]
    public void ExcludedProcessKeepsNoTitle()
    {
        var r = new Rig(options: new(TimeSpan.FromMinutes(5), true, ["excel.EXE"]));
        r.Tracker.Tick();
        r.Run(Min(1));
        var d = r.Day();
        Assert.All(d, e => { Assert.Equal("", e.Title); Assert.Equal(ActivityState.Excluded, e.State); });
        Assert.Equal(60, r.Seconds(ActivityState.Excluded));
    }

    [Fact]
    public void TitleIsStoredWhenEnabled()
    {
        var r = new Rig();
        r.Tracker.Tick();
        r.Run(Min(1));
        Assert.Equal("Book1.xlsx - Excel", r.Day()[0].Title);
    }
}
