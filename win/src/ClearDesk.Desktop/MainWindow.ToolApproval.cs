using System.Windows;
using Aurora.Tools;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private ToolApprovalPolicy? _approvalPolicy;
    internal void BindToolApproval(ToolApprovalPolicy policy)
    {
        _approvalPolicy = policy;
        Closed += (_, _) => { policy.SetEnabled(false); _approvalPolicy = null; };
        RefreshToolApproval();
    }
    private void RefreshToolApproval()
    {
        OneClickApproval.IsEnabled = _approvalPolicy is not null && !_messageClosed;
        var enabled = _approvalPolicy?.Enabled == true;
        OneClickApproval.Content = enabled ? "一键批准：开" : "一键批准：关";
        OneClickApproval.Foreground = enabled ? System.Windows.Media.Brushes.Coral : (System.Windows.Media.Brush)FindResource("InputMuted");
        OneClickApproval.ToolTip = enabled ? "关闭一键批准" : "开启一键批准";
    }
    private void OneClickApproval_OnClick(object sender, RoutedEventArgs e)
    {
        if (_approvalPolicy is null || _messageClosed) return;
        var enabled = !_approvalPolicy.Enabled;
        // Display the risks before granting any automatic approval.
        ShowToolRisk(enabled ? ToolApprovalPolicy.EnableWarning : "一键批准已关闭，后续操作恢复逐次批准。");
        _approvalPolicy.SetEnabled(enabled);
        RefreshToolApproval();
    }
    internal void ShowToolRisk(string text)
    {
        if (_messageClosed) throw new OperationCanceledException("对话窗口已关闭，未执行操作。");
        ShowFeedback(text); RecordChat("风险提示", text);
    }
}
