using System.Windows;
using System.Windows.Controls;
namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private const double MarkRestingInterval = 120;
    private void RefreshLightLayout()
    {
        LightAccountTop.Visibility = _accountBound ? Visibility.Visible : Visibility.Collapsed;
        LightAccountCompact.Visibility = _accountBound && !_historyExpanded ? Visibility.Visible : Visibility.Collapsed;
        MoreFunctions.Visibility = _accountBound ? Visibility.Collapsed : Visibility.Visible;
        MoreFunctions.Content = _accountBound ? "设置" : "更多功能";
        SendColumn.Width = new(_accountBound ? (_historyExpanded ? 130 : AccountActionsWidth) : (_historyExpanded ? 106 : 0));
        OneClickApproval.Visibility = _historyExpanded ? Visibility.Visible : Visibility.Collapsed;
        var approvals = (FrameworkElement)OneClickApproval.Parent;
        Grid.SetRow(approvals, 0); Grid.SetColumn(approvals, 2);
        approvals.Height = 36; approvals.VerticalAlignment = VerticalAlignment.Bottom;
        MarkToggle.VerticalAlignment = VerticalAlignment.Bottom;
        MarkToggle.Margin = new Thickness(0, 0, 0, 4);
        MarkAlignment.Y = 3.28125;
        Request.Height = _messageExpanded ? double.NaN : 36;
        Request.VerticalAlignment = VerticalAlignment.Bottom;
        RefreshAccount();
    }
    private void RefreshLightState()
    {
        RefreshGatewayConnection(); RefreshMoreFunctions();
    }
}
