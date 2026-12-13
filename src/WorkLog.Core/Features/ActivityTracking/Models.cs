using System.Diagnostics;

namespace WorkLog.Features.ActivityTracking;

public enum ActivityState { Active, Idle, Unknown, Excluded }

public sealed record WindowInfo(string ProcessName, string Title);

public sealed record ActivitySegment(
    long Id, DateTimeOffset Start, DateTimeOffset End, string ProcessName, string Title, ActivityState State)
{
    public long DurationSeconds => (long)(End - Start).TotalSeconds;
}

/// <summary>Win32 access, kept behind an interface so aggregation never touches the Windows API.</summary>
public interface IWindowProbe
{
    /// <summary>Foreground window, or null when it cannot be read.</summary>
    WindowInfo? GetForegroundWindow();

    /// <summary>Time since the last keyboard/mouse input, or null when it cannot be read.</summary>
    TimeSpan? GetIdleTime();
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
    long MonotonicMs { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public long MonotonicMs => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
}

public interface ISegmentStore
{
    long Insert(ActivitySegment segment);
    void Update(ActivitySegment segment);
    void Delete(long id);
}

public sealed class TrackingOptions
{
    private readonly HashSet<string> _excluded;

    public TrackingOptions(TimeSpan idleThreshold, bool captureTitles, IEnumerable<string> excludedProcesses)
    {
        IdleThreshold = idleThreshold;
        CaptureTitles = captureTitles;
        _excluded = new(excludedProcesses.Select(NormalizeProcess), StringComparer.OrdinalIgnoreCase);
    }

    public TimeSpan IdleThreshold { get; }
    public bool CaptureTitles { get; }
    public bool IsExcluded(string process) => _excluded.Contains(NormalizeProcess(process));

    public static string NormalizeProcess(string name)
    {
        name = name.Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }
}
