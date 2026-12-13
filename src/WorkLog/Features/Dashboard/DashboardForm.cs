using System.Data;
using WorkLog.Features.Dashboard;
using WorkLog.Features.Export;
using WorkLog.Features.Settings;
using WorkLog.Infrastructure.Database;

namespace WorkLog.Features.Dashboard;

internal sealed class DashboardForm : Form
{
    private readonly ActivityRepository _repo;
    private readonly Func<AppSettings> _settings;
    private readonly DateTimePicker _date = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly Label _totals = new() { Dock = DockStyle.Fill, AutoSize = false, Font = new Font(SystemFonts.DefaultFont.FontFamily, 11f, FontStyle.Bold) };
    private readonly DataGridView _apps = Grid(multi: false);
    private readonly DataGridView _detail = Grid(multi: true);
    private readonly TimeZoneInfo _tz = TimeZoneInfo.Local;

    public DashboardForm(ActivityRepository repo, Func<AppSettings> settings)
    {
        _repo = repo;
        _settings = settings;
        Text = "WorkLog ダッシュボード";
        Size = new Size(960, 680);
        StartPosition = FormStartPosition.CenterScreen;

        var refresh = new Button { Text = "更新", AutoSize = true };
        var export = new Button { Text = "CSV出力...", AutoSize = true };
        var delete = new Button { Text = "選択行を削除", AutoSize = true };
        refresh.Click += (_, _) => Reload();
        _date.ValueChanged += (_, _) => Reload();
        export.Click += (_, _) => ExportFlow.Run(this, SelectedDay, _repo, _settings());
        delete.Click += (_, _) => DeleteSelected();

        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        bar.Controls.AddRange([new Label { Text = "日付", AutoSize = true, Padding = new Padding(0, 6, 0, 0) }, _date, refresh, export, delete]);
        var note = new Label
        {
            Text = "※ 作業時間はキーボード・マウス操作に基づく推定値です。実際の業務時間や勤務時間を示すものではありません。",
            Dock = DockStyle.Fill, AutoSize = false, ForeColor = Color.DimGray,
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 70));
        layout.Controls.Add(bar, 0, 0);
        layout.Controls.Add(_totals, 0, 1);
        layout.Controls.Add(note, 0, 2);
        layout.Controls.Add(_apps, 0, 3);
        layout.Controls.Add(_detail, 0, 4);
        Controls.Add(layout);

        Activated += (_, _) => Reload();
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } }; // keep the instance for the tray menu
        Reload();
    }

    public DateOnly SelectedDay => DateOnly.FromDateTime(_date.Value);

    public void ShowDay(DateOnly day)
    {
        _date.Value = day.ToDateTime(TimeOnly.MinValue);
        Show();
        Activate();
        Reload();
    }

    private static DataGridView Grid(bool multi) => new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = multi,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells, RowHeadersVisible = false,
    };

    private void Reload()
    {
        var entries = _repo.GetDay(SelectedDay, _tz);
        var s = DaySummary.From(entries);
        _totals.Text = $"作業(推定) {Hms(s.ActiveSeconds)}   離席 {Hms(s.IdleSeconds)}   不明 {Hms(s.UnknownSeconds)}   除外 {Hms(s.ExcludedSeconds)}";

        var apps = new DataTable();
        apps.Columns.Add("アプリ");
        apps.Columns.Add("時間");
        foreach (var a in s.Apps) apps.Rows.Add(a.ProcessName, Hms(a.Seconds));
        _apps.DataSource = apps;

        var detail = new DataTable();
        detail.Columns.Add("id", typeof(long));
        foreach (var c in new[] { "開始", "終了", "アプリ", "タイトル", "状態", "秒" }) detail.Columns.Add(c);
        foreach (var e in entries)
            detail.Rows.Add(e.Id, Local(e.Start), Local(e.End), e.ProcessName, e.Title, e.State.ToString().ToLowerInvariant(), e.Seconds);
        _detail.DataSource = detail;
        _detail.Columns["id"]!.Visible = false;
    }

    private void DeleteSelected()
    {
        var ids = _detail.SelectedRows.Cast<DataGridViewRow>().Select(r => Convert.ToInt64(r.Cells["id"].Value)).ToList();
        if (ids.Count == 0) return;
        if (MessageBox.Show(this, $"選択した {ids.Count} 行を削除します。よろしいですか？", "WorkLog", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        _repo.DeleteByIds(ids);
        Reload();
    }

    private string Local(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, _tz).ToString("HH:mm:ss");
    private static string Hms(long seconds) => $"{seconds / 3600}:{seconds % 3600 / 60:00}:{seconds % 60:00}";
}
