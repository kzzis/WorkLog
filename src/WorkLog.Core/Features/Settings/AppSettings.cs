using System.Text.Json;

namespace WorkLog.Features.Settings;

public sealed class AppSettings
{
    public int IdleThresholdMinutes { get; set; } = 5;
    public bool CaptureTitles { get; set; }
    public List<string> ExcludedProcesses { get; set; } = [];
    public int RetentionDays { get; set; } = 30;
    public string? ExportFolder { get; set; }
    public bool StartWithLogon { get; set; }
    public bool ConsentGiven { get; set; }

    public AppSettings Clone() => new()
    {
        IdleThresholdMinutes = IdleThresholdMinutes,
        CaptureTitles = CaptureTitles,
        ExcludedProcesses = [.. ExcludedProcesses],
        RetentionDays = RetentionDays,
        ExportFolder = ExportFolder,
        StartWithLogon = StartWithLogon,
        ConsentGiven = ConsentGiven,
    };

    public AppSettings Normalize()
    {
        IdleThresholdMinutes = Math.Clamp(IdleThresholdMinutes, 1, 120);
        RetentionDays = Math.Clamp(RetentionDays, 1, 365);
        ExcludedProcesses = (ExcludedProcesses ?? []).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        return this;
    }
}

public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public AppSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path))?.Normalize() ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new(); // missing or corrupt file: start from defaults
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings.Normalize(), Json));
        File.Move(tmp, path, overwrite: true);
    }
}
