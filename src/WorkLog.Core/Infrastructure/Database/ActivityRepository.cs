using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;
using WorkLog.Features.ActivityTracking;

namespace WorkLog.Infrastructure.Database;

/// <summary>A stored segment clipped to one local day (what the dashboard and CSV show).</summary>
public sealed record LogEntry(
    long Id, DateTimeOffset Start, DateTimeOffset End, string ProcessName, string Title, ActivityState State)
{
    public long Seconds => (long)(End - Start).TotalSeconds;
}

public sealed class ActivityRepository : ISegmentStore, IDisposable
{
    private const string Fmt = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    private readonly SqliteConnection _db;

    /// <param name="path">Database file, or ":memory:".</param>
    public ActivityRepository(string path)
    {
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        _db.Open();
        _db.Execute("PRAGMA journal_mode=WAL;");
        _db.Execute("""
            CREATE TABLE IF NOT EXISTS activity_logs (
             id INTEGER PRIMARY KEY,
             started_at_utc TEXT NOT NULL,
             ended_at_utc TEXT NOT NULL,
             process_name TEXT NOT NULL,
             window_title TEXT NOT NULL DEFAULT '',
             state TEXT NOT NULL CHECK(state IN ('active','idle','unknown','excluded')),
             duration_seconds INTEGER NOT NULL CHECK(duration_seconds >= 0)
            );
            CREATE INDEX IF NOT EXISTS idx_activity_started ON activity_logs(started_at_utc);
            """);
    }

    public long Insert(ActivitySegment s) => InTransaction(tx => _db.ExecuteScalar<long>("""
        INSERT INTO activity_logs (started_at_utc, ended_at_utc, process_name, window_title, state, duration_seconds)
        VALUES (@Start, @End, @Process, @Title, @State, @Seconds);
        SELECT last_insert_rowid();
        """, Params(s), tx));

    public void Update(ActivitySegment s) => InTransaction(tx => _db.Execute("""
        UPDATE activity_logs SET started_at_utc=@Start, ended_at_utc=@End, process_name=@Process,
          window_title=@Title, state=@State, duration_seconds=@Seconds WHERE id=@Id
        """, Params(s), tx));

    public void Delete(long id) => DeleteByIds([id]);

    public void DeleteByIds(IEnumerable<long> ids) => InTransaction(tx =>
    {
        foreach (var id in ids) _db.Execute("DELETE FROM activity_logs WHERE id=@id", new { id }, tx);
        return 0;
    });

    public int PurgeEndedBefore(DateTimeOffset cutoff) => InTransaction(tx =>
        _db.Execute("DELETE FROM activity_logs WHERE ended_at_utc < @c", new { c = Format(cutoff) }, tx));

    public int DeleteAll() => InTransaction(tx => _db.Execute("DELETE FROM activity_logs", transaction: tx));

    /// <summary>Entries overlapping the local day, clipped to its boundaries so nothing is counted twice.</summary>
    public IReadOnlyList<LogEntry> GetDay(DateOnly day, TimeZoneInfo tz)
    {
        var from = TimeUtil.LocalDayStartUtc(day, tz);
        var to = TimeUtil.LocalDayStartUtc(day.AddDays(1), tz);
        var rows = _db.Query<Row>("""
            SELECT id AS Id, started_at_utc AS Started, ended_at_utc AS Ended, process_name AS Process,
                   window_title AS Title, state AS State
            FROM activity_logs
            WHERE ended_at_utc > @f AND started_at_utc < @t AND ended_at_utc > started_at_utc
            ORDER BY started_at_utc, id
            """, new { f = Format(from), t = Format(to) });
        return rows.Select(r => new LogEntry(
                r.Id,
                Max(Parse(r.Started), from),
                Min(Parse(r.Ended), to),
                r.Process, r.Title,
                Enum.Parse<ActivityState>(r.State, ignoreCase: true)))
            .ToList();
    }

    public void Dispose() => _db.Dispose();

    private sealed class Row
    {
        public long Id { get; set; }
        public string Started { get; set; } = "";
        public string Ended { get; set; } = "";
        public string Process { get; set; } = "";
        public string Title { get; set; } = "";
        public string State { get; set; } = "";
    }

    private static object Params(ActivitySegment s) => new
    {
        s.Id,
        Start = Format(s.Start),
        End = Format(s.End),
        Process = s.ProcessName,
        s.Title,
        State = s.State.ToString().ToLowerInvariant(),
        Seconds = s.DurationSeconds,
    };

    private T InTransaction<T>(Func<SqliteTransaction, T> work)
    {
        using var tx = _db.BeginTransaction();
        var result = work(tx);
        tx.Commit();
        return result;
    }

    private static string Format(DateTimeOffset t) => t.UtcDateTime.ToString(Fmt, CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string s) =>
        DateTimeOffset.ParseExact(s, Fmt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
