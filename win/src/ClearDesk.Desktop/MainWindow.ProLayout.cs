using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ClearDesk.Desktop;

// Mode-specific view only. Planner and WorkWorkspace retain task state and execution ownership.
public partial class MainWindow
{
    private void RefreshProLayout()
    {
        var pro = HasProSizing && _historyExpanded;
        var sidebar = pro && Width >= 720;
        SidebarColumn.Width = new(sidebar ? 240 : 0);
        ProSidebar.Visibility = sidebar ? Visibility.Visible : Visibility.Collapsed;
        VariantPicker.Width = pro ? 340 : double.NaN;
        VariantPicker.HorizontalAlignment = pro ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        ProConversationTitle.Visibility = pro && Width >= 1000 ? Visibility.Visible : Visibility.Collapsed;
        ChatSurface.Padding = pro ? new Thickness(12, 8, 18, 16) : new Thickness(12, 1, 12, 1);
        HistoryPane.BorderThickness = pro ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        HistoryPane.Padding = pro ? new Thickness(20, 9, 20, 10) : new Thickness(0, 9, 0, 10);
        HistoryPane.MaxWidth = pro ? 1100 : double.PositiveInfinity;
        Composer.MaxWidth = pro ? 1000 : double.PositiveInfinity;
        Composer.Margin = pro ? new Thickness(24, 0, 24, 0) : new Thickness(0);
        Composer.Background = pro ? new SolidColorBrush(Color.FromRgb(51, 51, 51)) : Brushes.Transparent;
        Composer.Padding = pro ? new Thickness(14, 12, 14, 8) : new Thickness(0);
        ComposerToolbar.Height = new(pro ? 36 : 0);
        SendColumn.Width = new(pro ? 36 : 0);
        ProSend.Visibility = ProTaskStatus.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRow(MarkToggle, pro ? 1 : 0);
        Grid.SetColumn(Request, pro ? 0 : 1); Grid.SetColumnSpan(Request, pro ? 3 : 1);
        MarkToggle.ToolTip = pro ? "收起窗口" : null;
        Request.AcceptsReturn = pro;
        ProTaskStatus.Text = string.IsNullOrWhiteSpace(Status.Text) ? "Aurora-pro" : Status.Text;
        var work = _workFiles?.Snapshot;
        ProTaskLabel.Text = work?.Summary is { Length: > 0 } summary ? summary : "任务与成果";
        ProTaskMeta.Text = work is null ? "待开始" : work.Status switch
        {
            "completed" => "已完成 · " + work.Artifacts.Length + " 个成果",
            "cancelled" => "已取消",
            "paused" => "已暂停",
            "waiting" => "等待补充",
            "interrupted" => "执行中断",
            "running" => "执行中 · " + work.Stages.Count(stage => stage.Status == "done") + "/" + work.Stages.Length + " 阶段",
            _ => "规划中"
        };
        ProConversationTitle.Text = _workFiles?.Snapshot?.Summary is { Length: > 0 } title ? title : "新任务";
        ChatSurface.Background = (Brush)FindResource(pro ? "ProSurface" : "InputSurface");
    }
    private async void ProSend_OnClick(object sender, RoutedEventArgs e) => await RunRequestAsync(Request.Text);
    private void ProNewTask_OnClick(object sender, RoutedEventArgs e)
    {
        _newWorkTask = true;
        if (_request is not null)
        {
            _queuedSteering.Clear();
            try { _planner.PauseTask(); }
            catch (Exception error) { ShowExternalError(error.Message); }
            finally { _request.Cancel(); }
        }
        Request.Clear(); Request.Focus();
        ShowFeedback("请输入新任务");
    }
    private void ProjectToggle_OnClick(object sender, RoutedEventArgs e) =>
        ProjectEntries.Visibility = ProjectEntries.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    private void ProjectMore_OnClick(object sender, RoutedEventArgs e)
    {
        ProjectActionsMenu.PlacementTarget = ProjectMore; ProjectActionsMenu.IsOpen = true;
    }
    private async void ProjectCommand_OnClick(object sender, RoutedEventArgs e)
    { if (sender is MenuItem { Tag: string command }) await RunRequestAsync(command); }
}
