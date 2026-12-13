using WorkLog.Features.Export;
using WorkLog.Features.Settings;
using WorkLog.Infrastructure;
using WorkLog.Infrastructure.Database;

namespace WorkLog.Features.Export;

/// <summary>Export for one day: render, let the user review the exact CSV text, then save.</summary>
internal static class ExportFlow
{
    public static void Run(IWin32Window? owner, DateOnly day, ActivityRepository repo, AppSettings settings)
    {
        var tz = TimeZoneInfo.Local;
        var entries = repo.GetDay(day, tz);
        if (entries.Count == 0)
        {
            MessageBox.Show(owner, "出力するログがありません。", "WorkLog");
            return;
        }

        var csv = CsvExporter.Render(entries, tz);
        using var preview = new ExportPreviewForm(csv, $"{day:yyyy-MM-dd} のCSV出力内容を確認してください");
        if (preview.ShowDialog(owner) != DialogResult.OK) return;

        var dir = string.IsNullOrWhiteSpace(settings.ExportFolder) ? AppPaths.DefaultExportDir : settings.ExportFolder;
        var path = Path.Combine(dir, $"worklog_{day:yyyy-MM-dd}.csv");
        try
        {
            CsvExporter.Save(path, csv);
            MessageBox.Show(owner, $"保存しました:\n{path}", "WorkLog");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(owner, $"保存に失敗しました:\n{e.Message}", "WorkLog", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
