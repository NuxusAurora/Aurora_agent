using System.Windows;
using Aurora.Work;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private WorkWorkspace? _workFiles;
    private Func<string, string, CancellationToken, Task>? _exportWork;
    private WorkWindow? _workWindow;
    private string? _workSteering;
    private bool _newWorkTask;
    internal void BindWorkFiles(WorkWorkspace work, Func<string, string, CancellationToken, Task> export)
    {
        _workFiles = work; _exportWork = export;
        WorkResults.IsEnabled = true;
        Closed += (_, _) => { _workWindow?.Close(); _workWindow = null; _workFiles = null; _exportWork = null; _workSteering = null; };
    }
    private void WorkResults_OnClick(object sender, RoutedEventArgs e)
    {
        if (_workFiles is null || _exportWork is null) return;
        if (_workWindow is not null) { _workWindow.Activate(); return; }
        _workWindow = new(_workFiles, _exportWork, async command =>
        {
            if (command == "新任务")
            {
                _newWorkTask = true;
                if (_request is not null) { _planner.PauseTask(); _request.Cancel(); }
                ShowFeedback("请输入新任务"); Request.Focus(); return;
            }
            await RunRequestAsync(command);
        });
        _workWindow.BindSize(new(System.IO.Path.GetDirectoryName(_workFiles.WorkspaceRoot)!, "work-results"));
        _workWindow.Closed += (_, _) => _workWindow = null;
        _workWindow.Show();
    }
    private static bool IsTaskCommand(string text) => text is "任务状态" or "查看任务" or "暂停" or "暂停任务" or "继续任务" or "继续上次任务" or "恢复任务" or "取消" or "停止" or "算了" or "取消任务" or "新对话" or "开始新对话";
}
