using WorkLog;
using WorkLog.Infrastructure;

using var guard = SingleInstanceGuard.TryAcquire(@"Local\WorkLog.SingleInstance");
if (guard is null)
{
    MessageBox.Show("WorkLog は既に起動しています（タスクトレイを確認してください）。", "WorkLog");
    return;
}

ApplicationConfiguration.Initialize();
Application.Run(new TrayApplicationContext());
