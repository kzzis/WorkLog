using System.Text;
using WorkLog.Features.ActivityTracking;
using WorkLog.Features.Export;
using WorkLog.Infrastructure.Database;

namespace WorkLog.Tests;

public class CsvExporterTests
{
    private static LogEntry Entry(string title, string app = "EXCEL", int seconds = 1800) =>
        new(1, DateTimeOffset.Parse("2026-12-10T00:00:00Z"), DateTimeOffset.Parse("2026-12-10T00:00:00Z").AddSeconds(seconds),
            app, title, ActivityState.Active);

    private static readonly TimeZoneInfo Jst = TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST");

    [Fact]
    public void MatchesSpecExample()
    {
        var csv = CsvExporter.Render([Entry("ERP要件定義書.xlsx - Excel")], Jst);
        Assert.Equal(
            "start_time,end_time,app,title,state,duration_seconds\r\n" +
            "2026-12-10T09:00:00+09:00,2026-12-10T09:30:00+09:00,EXCEL,ERP要件定義書.xlsx - Excel,active,1800\r\n", csv);
    }

    [Fact]
    public void QuotesCommasQuotesAndNewlines()
    {
        var csv = CsvExporter.Render([Entry("a,\"b\"\nc")], Jst);
        Assert.Contains("\"a,\"\"b\"\"\nc\"", csv);
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+cmd")]
    [InlineData("-2")]
    [InlineData("@SUM(A1)")]
    public void FormulaCellsAreEscaped(string title)
    {
        var csv = CsvExporter.Render([Entry(title)], Jst);
        Assert.DoesNotContain("," + title + ",", csv);
        Assert.Contains("'" + title, csv);
    }

    [Fact]
    public void SavedFileHasUtf8Bom()
    {
        var path = Path.Combine(Path.GetTempPath(), $"worklog-{Guid.NewGuid():N}.csv");
        try
        {
            CsvExporter.Save(path, CsvExporter.Render([Entry("日本語")], Jst));
            var bytes = File.ReadAllBytes(path);
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
            Assert.Contains("日本語", Encoding.UTF8.GetString(bytes));
        }
        finally { File.Delete(path); }
    }
}
