using System.Windows;
using Aurora.Work;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private WorkWorkspace? _workFiles;
    private bool _newWorkTask;
    private bool _newTaskConversationResetPending;
    internal void BindWorkFiles(WorkWorkspace work)
    {
        _workFiles = work;
        Closed += (_, _) => { _workFiles = null; _queuedSteering.Clear(); };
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
