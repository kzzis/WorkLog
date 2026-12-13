namespace WorkLog.Infrastructure;

public static class AppPaths
{
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorkLog");

    public static string DatabaseFile => Path.Combine(DataDir, "worklog.db");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string DefaultExportDir => Path.Combine(DataDir, "exports");
}
