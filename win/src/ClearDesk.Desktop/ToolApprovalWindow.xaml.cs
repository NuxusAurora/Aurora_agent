using System.Windows;
using Aurora.Tools;

namespace ClearDesk.Desktop;

internal partial class ToolApprovalWindow : Window
{
    private readonly TaskCompletionSource<bool> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationTokenRegistration _registration;
    internal Task<bool> Result => _result.Task;
    internal ToolApprovalWindow(ToolApproval approval, CancellationToken cancellation)
    {
        InitializeComponent(); OperationLabel.Text = Label(approval.Tool);
        if (Application.Current.MainWindow is { IsVisible: true } owner && !ReferenceEquals(owner, this))
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetBinding(TopmostProperty, new System.Windows.Data.Binding(nameof(Topmost)) { Source = owner });
        }
        Height = Math.Min(580, Math.Max(360, SystemParameters.WorkArea.Height - 32));
        Width = Math.Min(520, Math.Max(420, SystemParameters.WorkArea.Width - 32));
        OriginalRequest.Text = approval.UserRequest; Details.Text = approval.Details;
        if (approval.Tool == "run_shell") ScopeNote.Text = "命令以你的 Windows 账户运行，可影响工作区外的文件和系统；不会自动提权。仅允许这一次。";
        if (approval.Risk.Length > 0) ScopeNote.Text = (approval.RiskLevel == ToolRiskLevel.Unassessed ? "需要确认：" : "重大风险：") +
            approval.Risk + " 仅允许这一次；关闭窗口将拒绝操作。";
        Loaded += (_, _) => DenyButton.Focus(); // Enter never silently grants permission.
        Closed += (_, _) => { _registration.Dispose(); _result.TrySetResult(false); Details.Clear(); OriginalRequest.Clear(); };
        _registration = cancellation.Register(() => Dispatcher.BeginInvoke(() => { _result.TrySetCanceled(cancellation); Close(); }));
    }
    private void Deny_OnClick(object sender, RoutedEventArgs e) { _result.TrySetResult(false); Close(); }
    private void Allow_OnClick(object sender, RoutedEventArgs e) { _result.TrySetResult(true); Close(); }
    private static string Label(string tool) => tool switch
    {
        "desktop.plan" => "修改桌面组件或设置", "application.exit" => "退出 Aurora", "application.restart" => "重启 Aurora",
        "results.open" => "打开结果链接", "results.save" => "另存为结果文件",
        "read_file" => "读取工作区外的文件", "write_file" or "edit_file" => "修改工作区外的文件",
        "list_files" or "search_files" => "查找工作区外的文件", "run_shell" => "运行 PowerShell 命令",
        "fetch_url" => "读取网页内容", "open_url" => "在浏览器打开网页", "list_windows" => "读取当前窗口列表",
        "inspect_window" => "读取窗口控件", "invoke_control" => "点击窗口控件", "set_control_value" => "填写窗口控件",
        "capture_window" or "observe_window" => "查看窗口画面", "click_window" => "点击窗口", "type_window" => "输入文字",
        "key_window" => "发送按键", "scroll_window" => "滚动窗口", "drag_window" => "拖动窗口内容",
        "verify_window" or "verify_visual" => "验证窗口结果", "browser_tabs" => "查看 Aurora 浏览器标签",
        "browser_open" or "browser_navigate" => "打开网页", "browser_restore" => "恢复网页标签", "browser_frame" => "切换网页框架",
        "browser_inspect" => "读取网页", "browser_click" => "点击网页控件", "browser_type" => "填写网页控件",
        "browser_select" => "选择网页选项", "browser_upload" => "上传文件", "browser_download" => "下载文件",
        "browser_scroll" => "滚动网页", "browser_key" => "发送网页按键", "browser_history" => "切换历史页面",
        "browser_wait" => "等待网页内容", "browser_capture" => "截取网页画面", "browser_verify" => "验证网页结果", "browser_close" => "关闭网页标签", _ => tool
    };
}
