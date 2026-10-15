using System.Windows;
using Aurora.Work;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private WorkWorkspace? _workFiles;
    private Func<string, string, CancellationToken, Task>? _exportWork;
    private WorkWindow? _workWindow;
    private bool _newWorkTask;
    private bool _newTaskConversationResetPending;
    internal void BindWorkFiles(WorkWorkspace work, Func<string, string, CancellationToken, Task> export)
    {
        _workFiles = work; _exportWork = export;
        WorkResults.IsEnabled = true;
        Closed += (_, _) => { _workWindow?.Close(); _workWindow = null; _workFiles = null; _exportWork = null; _queuedSteering.Clear(); };
    }
    private void WorkResults_OnClick(object sender, RoutedEventArgs e)
    {
        if (_workFiles is null || _exportWork is null) return;
        if (_workWindow is not null) { _workWindow.Activate(); return; }
        _workWindow = new(_workFiles, _exportWork, async command =>
        {
            if (command == "新任务")
            {
                BeginNewTask(); return;
            }
            await RunRequestAsync(command);
        });
        var preferencesRoot = _projectHub?.Active.DataRoot ?? System.IO.Path.GetDirectoryName(_workFiles.WorkspaceRoot)!;
        _workWindow.BindSize(new(preferencesRoot, "work-results"));
        _workWindow.Closed += (_, _) => _workWindow = null;
        _workWindow.Show();
    }
    private static bool IsTaskCommand(string text) => text is "任务状态" or "查看任务" or "暂停" or "暂停任务" or "继续任务" or "继续上次任务" or "恢复任务" or "取消" or "停止" or "算了" or "取消任务" or "新对话" or "开始新对话";

    private void BeginNewTask()
    {
        if (_projectHub is not null) { ProjectUi(() => _projectHub.NewChat(_projectHub.Active.Project.Id)); return; }
        _queuedSteering.Clear();
        if (_request is null)
        {
            try { _planner.BeginTask(); }
            catch (Exception error) { ShowExternalError(error.Message); return; }
            CompleteNewTaskPresentation();
            return;
        }
        _newTaskConversationResetPending = true;
        try { _planner.PauseTask(); }
        catch (Exception error) { ShowExternalError(error.Message); }
        finally { _request.Cancel(); }
    }
    private void CompleteNewTaskPresentation()
    {
        _newWorkTask = true;
        ClearCurrentTranscript();
        ClearFeedback();
        Status.Text = "";
        Result.Text = "";
        Request.Clear();
        RefreshProLayout();
        Request.Focus();
    }
}
