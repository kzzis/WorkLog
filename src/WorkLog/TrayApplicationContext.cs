using System.Diagnostics;
using Microsoft.Win32;
using WorkLog.Features.ActivityTracking;
using WorkLog.Features.Dashboard;
using WorkLog.Features.Export;
using WorkLog.Features.Settings;
using WorkLog.Infrastructure;
using WorkLog.Infrastructure.Database;
using WorkLog.Infrastructure.Win32;

namespace WorkLog;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly SettingsStore _settingsStore = new(AppPaths.SettingsFile);
    private readonly ActivityRepository _repo;
    private readonly ActivityTracker _tracker;
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 5000 };
    private readonly Control _ui = new(); // marshals SystemEvents (other thread) onto the UI thread
    private readonly Icon _onIcon = MakeIcon(Color.SeaGreen);
    private readonly Icon _offIcon = MakeIcon(Color.Gray);
    private readonly ToolStripMenuItem _toggle = new();
    private AppSettings _settings;
    private TrackingOptions _options;
    private DashboardForm? _dashboard;
    private bool _recording;
    private bool _suspended; // locked / asleep / logged off: recording stays "on" but sampling pauses
    private DateOnly _lastPurge;

    public TrayApplicationContext()
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        _settings = _settingsStore.Load();
        _options = BuildOptions(_settings);
        _repo = new ActivityRepository(AppPaths.DatabaseFile);
        _tracker = new ActivityTracker(new Win32WindowProbe(), new SystemClock(), _repo, () => _options);
        _ = _ui.Handle;

        var menu = new ContextMenuStrip();
        menu.Items.Add("本日のログ", null, (_, _) => ShowDashboard());
        menu.Items.Add("CSV出力", null, (_, _) => ExportFlow.Run(null, Today, _repo, _settings));
        menu.Items.Add("保存フォルダ", null, (_, _) => OpenDataFolder());
        menu.Items.Add(new ToolStripSeparator());
        _toggle.Click += (_, _) => { if (_recording) StopRecording(); else StartRecording(); };
        menu.Items.Add(_toggle);
        menu.Items.Add("設定", null, (_, _) => ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("終了", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowDashboard();
        _timer.Tick += (_, _) => OnTick();

        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;

        PurgeOldLogs();
        UpdateUi();
        // First run: nothing is recorded until the user explicitly agrees. Later runs resume.
        StartRecording(); // shows the consent dialog on first run; stays stopped if declined
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private static TrackingOptions BuildOptions(AppSettings s) =>
        new(TimeSpan.FromMinutes(s.IdleThresholdMinutes), s.CaptureTitles, s.ExcludedProcesses);

    private bool EnsureConsent()
    {
        if (_settings.ConsentGiven) return true;
        var ok = MessageBox.Show(
            "WorkLog は、この PC の本人の作業履歴を記録し、日報作成用の CSV を出力するツールです。\n\n" +
            "【記録する内容】\n・前面ウィンドウのアプリ名（プロセス名）\n・ウィンドウタイトル（設定で有効にした場合のみ）\n・操作の有無（離席判定）\n\n" +
            "【記録しない内容】\nキー入力、画面、クリップボード、ブラウザURL、メール本文\n\n" +
            "データはこの PC 内（%LOCALAPPDATA%\\WorkLog）にのみ保存され、自動送信されません。\n" +
            "記録を開始しますか？",
            "WorkLog - 記録開始の確認", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes;
        if (ok)
        {
            _settings.ConsentGiven = true;
            _settingsStore.Save(_settings);
        }
        return ok;
    }

    private void StartRecording()
    {
        if (_recording || !EnsureConsent()) return;
        _recording = true;
        _suspended = false;
        _tracker.Break();
        _timer.Start();
        UpdateUi();
    }

    private void StopRecording()
    {
        if (!_recording) return;
        if (!_suspended) SafeTick();
        _timer.Stop();
        _tracker.Break();
        _recording = false;
        UpdateUi();
    }

    private void OnTick()
    {
        if (_suspended) return;
        if (_lastPurge != Today) PurgeOldLogs();
        SafeTick();
    }

    private void SafeTick()
    {
        try { _tracker.Tick(); }
        catch (Exception e)
        {
            // Never keep running with a broken store; tell the user instead of failing silently.
            StopRecording();
            _tray.ShowBalloonTip(5000, "WorkLog", $"保存に失敗したため記録を停止しました: {e.Message}", ToolTipIcon.Error);
        }
    }

    private void PurgeOldLogs()
    {
        _lastPurge = Today;
        try { _repo.PurgeEndedBefore(DateTimeOffset.UtcNow.AddDays(-_settings.RetentionDays)); }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException) { /* retry at next tick of a new day */ _lastPurge = default; }
    }

    private void Post(Action a) => _ui.BeginInvoke(a);

    private void Pause() { _suspended = true; _tracker.Break(); UpdateUi(); }
    private void Resume() { _suspended = false; _tracker.Break(); UpdateUi(); }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e) => Post(() =>
    {
        if (!_recording) return;
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff
                or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect: Pause(); break;
            case SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon
                or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect: Resume(); break;
        }
    });

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e) => Post(() =>
    {
        if (!_recording) return;
        if (e.Mode == PowerModes.Suspend) Pause();
        else if (e.Mode == PowerModes.Resume) Resume();
    });

    private void OnSessionEnding(object? sender, SessionEndingEventArgs e) => Post(() => _tracker.Break());

    private void ShowDashboard()
    {
        _dashboard ??= new DashboardForm(_repo, () => _settings);
        _dashboard.ShowDay(Today);
    }

    private void ShowSettings()
    {
        using var form = new SettingsForm(_settings, () => { _repo.DeleteAll(); _tracker.Break(); });
        if (form.ShowDialog() != DialogResult.OK) return;
        _settings = form.Result;
        _options = BuildOptions(_settings);
        _settingsStore.Save(_settings);
        StartupRegistration.Set(_settings.StartWithLogon);
        _tracker.Break(); // the next sample starts a fresh segment under the new rules
        PurgeOldLogs();
    }

    private static void OpenDataFolder()
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        Process.Start(new ProcessStartInfo(AppPaths.DataDir) { UseShellExecute = true });
    }

    private void UpdateUi()
    {
        _toggle.Text = _recording ? "記録停止" : "記録開始";
        _tray.Icon = _recording && !_suspended ? _onIcon : _offIcon;
        _tray.Text = !_recording ? "WorkLog: 停止中" : _suspended ? "WorkLog: 一時停止（ロック/スリープ中）" : "WorkLog: 記録中";
    }

    private static Icon MakeIcon(Color color)
    {
        using var bmp = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, 1, 1, 13, 13);
        }
        var h = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(h).Clone();
        NativeMethods.DestroyIcon(h);
        return icon;
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionEnding -= OnSessionEnding;
        StopRecording();
        _tray.Visible = false;
        _tray.Dispose();
        _timer.Dispose();
        _dashboard?.Dispose();
        _repo.Dispose();
        base.ExitThreadCore();
    }
}
