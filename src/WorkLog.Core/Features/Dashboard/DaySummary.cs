using WorkLog.Features.ActivityTracking;
using WorkLog.Infrastructure.Database;

namespace WorkLog.Features.Dashboard;

public sealed record AppTotal(string ProcessName, long Seconds);

public sealed record DaySummary(
    long ActiveSeconds, long IdleSeconds, long UnknownSeconds, long ExcludedSeconds, IReadOnlyList<AppTotal> Apps)
{
    public static DaySummary From(IReadOnlyList<LogEntry> entries)
    {
        long Sum(ActivityState s) => entries.Where(e => e.State == s).Sum(e => e.Seconds);
        var apps = entries
            .Where(e => e.State is ActivityState.Active or ActivityState.Excluded)
            .GroupBy(e => e.ProcessName, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppTotal(g.Key, g.Sum(e => e.Seconds)))
            .OrderByDescending(a => a.Seconds)
            .ToList();
        return new(Sum(ActivityState.Active), Sum(ActivityState.Idle), Sum(ActivityState.Unknown), Sum(ActivityState.Excluded), apps);
    }
}
