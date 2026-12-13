using WorkLog.Features.ActivityTracking;
using WorkLog.Features.Dashboard;
using WorkLog.Infrastructure.Database;

namespace WorkLog.Tests;

public class RepositoryTests
{
    private static ActivitySegment Seg(string start, string end, string proc = "EXCEL", ActivityState st = ActivityState.Active) =>
        new(0, DateTimeOffset.Parse(start), DateTimeOffset.Parse(end), proc, "", st);

    [Fact]
    public void DayQueryClipsAcrossLocalMidnightWithoutDoubleCounting()
    {
        using var repo = new ActivityRepository(":memory:");
        repo.Insert(Seg("2026-12-10T14:59:00Z", "2026-12-10T15:01:00Z")); // 23:59-00:01 JST
        var jst = TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST");
        var d10 = repo.GetDay(new DateOnly(2026, 12, 10), jst).Sum(e => e.Seconds);
        var d11 = repo.GetDay(new DateOnly(2026, 12, 11), jst).Sum(e => e.Seconds);
        Assert.Equal(60, d10);
        Assert.Equal(60, d11);
    }

    [Fact]
    public void UpdateAndDeleteWork()
    {
        using var repo = new ActivityRepository(":memory:");
        var id = repo.Insert(Seg("2026-12-10T01:00:00Z", "2026-12-10T01:01:00Z"));
        repo.Update(Seg("2026-12-10T01:00:00Z", "2026-12-10T01:02:00Z") with { Id = id });
        Assert.Equal(120, repo.GetDay(new DateOnly(2026, 12, 10), TimeZoneInfo.Utc).Single().Seconds);
        repo.Delete(id);
        Assert.Empty(repo.GetDay(new DateOnly(2026, 12, 10), TimeZoneInfo.Utc));
    }

    [Fact]
    public void DeleteByIdsRemovesOnlySelectedRows()
    {
        using var repo = new ActivityRepository(":memory:");
        var a = repo.Insert(Seg("2026-12-10T01:00:00Z", "2026-12-10T01:01:00Z"));
        repo.Insert(Seg("2026-12-10T02:00:00Z", "2026-12-10T02:01:00Z"));
        repo.DeleteByIds([a]);
        Assert.Single(repo.GetDay(new DateOnly(2026, 12, 10), TimeZoneInfo.Utc));
    }

    [Fact]
    public void PurgeRemovesOnlyLogsPastRetention()
    {
        using var repo = new ActivityRepository(":memory:");
        repo.Insert(Seg("2026-11-01T01:00:00Z", "2026-11-01T01:01:00Z"));
        repo.Insert(Seg("2026-12-10T01:00:00Z", "2026-12-10T01:01:00Z"));
        var removed = repo.PurgeEndedBefore(DateTimeOffset.Parse("2026-12-10T00:00:00Z").AddDays(-30));
        Assert.Equal(1, removed);
        Assert.Single(repo.GetDay(new DateOnly(2026, 12, 10), TimeZoneInfo.Utc));
    }

    [Fact]
    public void DeleteAllEmptiesTheTable()
    {
        using var repo = new ActivityRepository(":memory:");
        repo.Insert(Seg("2026-12-10T01:00:00Z", "2026-12-10T01:01:00Z"));
        Assert.Equal(1, repo.DeleteAll());
        Assert.Empty(repo.GetDay(new DateOnly(2026, 12, 10), TimeZoneInfo.Utc));
    }

    [Fact]
    public void FileDatabaseUsesWal()
    {
        var path = Path.Combine(Path.GetTempPath(), $"worklog-test-{Guid.NewGuid():N}.db");
        try
        {
            using (var repo = new ActivityRepository(path)) repo.Insert(Seg("2026-12-10T01:00:00Z", "2026-12-10T01:01:00Z"));
            using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode";
            Assert.Equal("wal", cmd.ExecuteScalar());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*")) File.Delete(f);
        }
    }

    [Fact]
    public void SummaryTotalsPerStateAndApp()
    {
        using var repo = new ActivityRepository(":memory:");
        repo.Insert(Seg("2026-12-10T01:00:00Z", "2026-12-10T01:01:00Z", "EXCEL"));
        repo.Insert(Seg("2026-12-10T01:01:00Z", "2026-12-10T01:03:00Z", "CHROME"));
        repo.Insert(Seg("2026-12-10T01:03:00Z", "2026-12-10T01:04:00Z", ActivityTracker.IdleName, ActivityState.Idle));
        var s = DaySummary.From(repo.GetDay(new DateOnly(2026, 12, 10), TimeZoneInfo.Utc));
        Assert.Equal(180, s.ActiveSeconds);
        Assert.Equal(60, s.IdleSeconds);
        Assert.Equal("CHROME", s.Apps[0].ProcessName);
        Assert.Equal(2, s.Apps.Count);
    }
}
