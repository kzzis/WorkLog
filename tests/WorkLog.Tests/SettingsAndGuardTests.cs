using WorkLog.Features.Settings;
using WorkLog.Infrastructure;

namespace WorkLog.Tests;

public class SettingsAndGuardTests
{
    [Fact]
    public void DefaultsAreSafe()
    {
        var s = new AppSettings();
        Assert.Equal(5, s.IdleThresholdMinutes);
        Assert.Equal(30, s.RetentionDays);
        Assert.False(s.CaptureTitles);
        Assert.False(s.StartWithLogon);
        Assert.False(s.ConsentGiven);
    }

    [Fact]
    public void RoundTripAndNormalize()
    {
        var path = Path.Combine(Path.GetTempPath(), $"worklog-{Guid.NewGuid():N}", "settings.json");
        try
        {
            var store = new SettingsStore(path);
            store.Save(new AppSettings { IdleThresholdMinutes = 999, ExcludedProcesses = [" keepass ", ""], CaptureTitles = true });
            var loaded = store.Load();
            Assert.Equal(120, loaded.IdleThresholdMinutes);
            Assert.Equal(new[] { "keepass" }, loaded.ExcludedProcesses.ToArray());
            Assert.True(loaded.CaptureTitles);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public void CorruptSettingsFallBackToDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"worklog-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ not json");
        try { Assert.Equal(5, new SettingsStore(path).Load().IdleThresholdMinutes); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SecondInstanceIsRejected()
    {
        var name = $"Local\\WorkLog.Test.{Guid.NewGuid():N}";
        using var first = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(first);
        Assert.Null(SingleInstanceGuard.TryAcquire(name));
    }
}
