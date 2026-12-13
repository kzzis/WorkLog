using WorkLog.Features.Settings;

namespace WorkLog.Features.Settings;

internal sealed class SettingsForm : Form
{
    private readonly NumericUpDown _idle = new() { Minimum = 1, Maximum = 120 };
    private readonly NumericUpDown _retention = new() { Minimum = 1, Maximum = 365 };
    private readonly CheckBox _titles = new() { Text = "ウィンドウタイトルを収集する（機密情報が含まれる場合があります）", AutoSize = true };
    private readonly CheckBox _logon = new() { Text = "Windowsログオン時に自動起動する", AutoSize = true };
    private readonly TextBox _excluded = new() { Multiline = true, Height = 80, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill };

    public AppSettings Result { get; }

    public SettingsForm(AppSettings current, Action deleteAllLogs)
    {
        Result = current.Clone();
        Text = "WorkLog 設定";
        Size = new Size(560, 480);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;

        _idle.Value = Result.IdleThresholdMinutes;
        _retention.Value = Result.RetentionDays;
        _titles.Checked = Result.CaptureTitles;
        _logon.Checked = Result.StartWithLogon;
        _excluded.Text = string.Join(Environment.NewLine, Result.ExcludedProcesses);
        _folder.Text = Result.ExportFolder ?? "";

        _titles.CheckedChanged += (_, _) =>
        {
            if (_titles.Checked && !Confirm("タイトルにはファイル名・メール件名・顧客名などの機密情報が含まれることがあります。\n収集を有効にしますか？（除外プロセスと削除機能で管理できます）"))
                _titles.Checked = false;
        };

        var browse = new Button { Text = "参照...", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) _folder.Text = dlg.SelectedPath;
        };
        var wipe = new Button { Text = "全ログを削除...", AutoSize = true };
        wipe.Click += (_, _) =>
        {
            if (Confirm("保存されているすべてのログを削除します。元に戻せません。よろしいですか？")) deleteAllLogs();
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = ok;
        CancelButton = cancel;
        ok.Click += (_, _) => Apply();

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(10) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        void Row(string label, Control c, Control? extra = null, int height = 32)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            var r = grid.RowCount++;
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Padding = new Padding(0, 6, 0, 0) }, 0, r);
            grid.Controls.Add(c, 1, r);
            if (extra is not null) grid.Controls.Add(extra, 2, r);
        }
        Row("離席とみなす時間（分）", _idle);
        Row("保存期間（日）", _retention);
        Row("タイトル収集", _titles);
        Row("除外プロセス（1行1つ）", _excluded, null, 90);
        Row("CSV出力先", _folder, browse);
        Row("自動起動", _logon);
        Row("データ", wipe);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(8) };
        buttons.Controls.AddRange([cancel, ok]);
        Controls.AddRange([grid, buttons]);
    }

    private void Apply()
    {
        Result.IdleThresholdMinutes = (int)_idle.Value;
        Result.RetentionDays = (int)_retention.Value;
        Result.CaptureTitles = _titles.Checked;
        Result.StartWithLogon = _logon.Checked;
        Result.ExcludedProcesses = _excluded.Lines.ToList();
        Result.ExportFolder = string.IsNullOrWhiteSpace(_folder.Text) ? null : _folder.Text.Trim();
        Result.Normalize();
    }

    private bool Confirm(string message) =>
        MessageBox.Show(this, message, "WorkLog", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
}
