namespace WorkLog.Features.Export;

internal sealed class ExportPreviewForm : Form
{
    public ExportPreviewForm(string csv, string caption)
    {
        Text = "CSV出力の確認";
        Size = new Size(900, 600);
        StartPosition = FormStartPosition.CenterParent;

        var label = new Label { Text = caption + "（機密情報が含まれていないか確認してください）", Dock = DockStyle.Top, Height = 28, Padding = new Padding(6, 6, 0, 0) };
        var box = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
            Dock = DockStyle.Fill, Font = new Font(FontFamily.GenericMonospace, 9f), Text = csv,
        };
        var save = new Button { Text = "保存", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 40, Padding = new Padding(6) };
        buttons.Controls.AddRange([cancel, save]);

        Controls.AddRange([box, label, buttons]);
        AcceptButton = save;
        CancelButton = cancel;
        box.Select(0, 0);
    }
}
