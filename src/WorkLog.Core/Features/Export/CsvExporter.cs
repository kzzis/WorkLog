using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using WorkLog.Infrastructure.Database;

namespace WorkLog.Features.Export;

public static class CsvExporter
{
    private static readonly string[] Header = ["start_time", "end_time", "app", "title", "state", "duration_seconds"];

    /// <summary>RFC 4180 CSV text (CRLF). Cells that Excel would read as formulas are escaped.</summary>
    public static string Render(IEnumerable<LogEntry> entries, TimeZoneInfo tz)
    {
        using var sw = new StringWriter(CultureInfo.InvariantCulture);
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            NewLine = "\r\n",
            InjectionOptions = InjectionOptions.Escape,
            InjectionEscapeCharacter = '\'',
        };
        using (var csv = new CsvWriter(sw, config))
        {
            foreach (var h in Header) csv.WriteField(h);
            csv.NextRecord();
            foreach (var e in entries)
            {
                csv.WriteField(Iso(e.Start, tz));
                csv.WriteField(Iso(e.End, tz));
                csv.WriteField(e.ProcessName);
                csv.WriteField(e.Title);
                csv.WriteField(e.State.ToString().ToLowerInvariant());
                csv.WriteField(e.Seconds);
                csv.NextRecord();
            }
        }
        return sw.ToString();
    }

    public static void Save(string path, string csv)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string Iso(DateTimeOffset utc, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTime(utc, tz).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
}
