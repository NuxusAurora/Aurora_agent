using System.Windows;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private bool _newTaskConversationResetPending;
    private static bool IsTaskCommand(string text) => text is "任务状态" or "查看任务" or "暂停" or "暂停任务" or "继续任务" or "继续上次任务" or "恢复任务" or "取消" or "停止" or "算了" or "取消任务" or "新对话" or "开始新对话";

    private void BeginNewTask()
    {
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
        ClearCurrentTranscript();
        ClearFeedback();
        Status.Text = "";
        Result.Text = "";
        Request.Clear();
        RefreshLightLayout();
        Request.Focus();
    }
}
