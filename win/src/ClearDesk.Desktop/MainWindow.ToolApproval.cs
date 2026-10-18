using System.Windows;
using System.Windows.Controls;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private ToolApprovalPolicy? _approvalPolicy;
    internal void BindToolApproval(ToolApprovalPolicy policy)
    {
        _approvalPolicy = policy;
        Closed += (_, _) => { ToolPermissionsMenu.IsOpen = false; policy.SetEnabled(false); _approvalPolicy = null; };
        RefreshToolApproval();
    }
    private void RefreshToolApproval()
    {
        OneClickApproval.IsEnabled = _approvalPolicy is not null && !_messageClosed;
        var mode = _approvalPolicy?.Mode ?? ToolPermissionMode.Manual;
        OneClickApproval.Content = mode switch { ToolPermissionMode.FullAccess => "完全访问", ToolPermissionMode.Automatic => "一键批准", _ => "逐次确认" };
        OneClickApproval.Foreground = mode != ToolPermissionMode.Manual ? System.Windows.Media.Brushes.Coral : (System.Windows.Media.Brush)FindResource("InputMuted");
        OneClickApproval.ToolTip = "工具权限 · 仅本次运行";
        ManualPermission.IsChecked = mode == ToolPermissionMode.Manual;
        AutomaticPermission.IsChecked = mode == ToolPermissionMode.Automatic;
        FullAccessPermission.IsChecked = mode == ToolPermissionMode.FullAccess;
        System.Windows.Automation.AutomationProperties.SetName(OneClickApproval, "工具权限：" + OneClickApproval.Content);
    }
    private void OneClickApproval_OnClick(object sender, RoutedEventArgs e)
    {
        if (_approvalPolicy is null || _messageClosed) return;
        RefreshToolApproval();
        ToolPermissionsMenu.PlacementTarget = OneClickApproval;
        ToolPermissionsMenu.IsOpen = true;
    }
    private void ToolPermission_OnClick(object sender, RoutedEventArgs e)
    {
        if (_approvalPolicy is null || _messageClosed || sender is not MenuItem { Tag: string value } ||
            !Enum.TryParse<ToolPermissionMode>(value, out var mode) || !Enum.IsDefined(mode)) return;
        if (_approvalPolicy.Mode != mode)
        {
            ShowToolRisk(mode switch
            {
                ToolPermissionMode.FullAccess => ToolApprovalPolicy.FullAccessWarning,
                ToolPermissionMode.Automatic => ToolApprovalPolicy.EnableWarning,
                _ => "逐次确认已开启，后续操作恢复单次批准。"
            });
            _approvalPolicy.SetMode(mode);
        }
        ToolPermissionsMenu.IsOpen = false;
        RefreshToolApproval();
    }
    internal void ShowToolRisk(string text)
    {
        if (_messageClosed) throw new OperationCanceledException("对话窗口已关闭，未执行操作。");
        ShowFeedback(text); RecordChat("风险提示", text);
    }
}
