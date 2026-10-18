namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private readonly List<string> _queuedSteering = [];
    private ChatMessage? _activityMessage;
    internal string CurrentActivity => _activityMessage?.Text ?? "";
    internal event Action<string>? ExternalActivity;
    private static string DesktopActivity(string kind) => kind switch
    {
        "open_website" => "正在打开网页…",
        "open_app" or "open_dock_item" => "正在打开软件…",
        "import_lrc" => "正在导入歌词…",
        "media_control" => "正在调整播放状态…",
        "set_icons_visible" or "arrange_icons" or "restore_icons" => "正在调整桌面图标…",
        "create_widget" => "正在创建组件…",
        "update_widget" => "正在更新组件…",
        "move_widget" or "arrange_widgets" => "正在排列组件…",
        "remove_widget" => "正在移除组件…",
        "configure_dock" => "正在调整底栏…",
        "save_template" => "正在保存模板…",
        "apply_template" => "正在应用模板…",
        "undo" => "正在撤销组件调整…",
        "quit" => "正在关闭 Aurora…",
        _ => "正在调整桌面组件…"
    };

    private void ShowActivity(string text)
    {
        if (_messageClosed) return;
        var index = ActivityIndex();
        _activityMessage = new("Aurora", text);
        if (index < 0) _chatHistory.Add(_activityMessage); else _chatHistory[index] = _activityMessage;
        // One transient row; no token-by-token transcript or model reasoning persistence.
        ShowFeedback(text);
        QueueMessageRefresh();
        ExternalActivity?.Invoke(text);
    }
    private void EndActivity()
    {
        var index = ActivityIndex();
        if (index >= 0) _chatHistory.RemoveAt(index);
        _activityMessage = null;
    }
    private int ActivityIndex()
    {
        for (var index = 0; index < _chatHistory.Count; index++)
            if (ReferenceEquals(_chatHistory[index], _activityMessage)) return index;
        return -1;
    }
}
