using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace ClearDesk.Desktop;

// Mode-specific view only. Planner and WorkWorkspace retain task state and execution ownership.
public partial class MainWindow
{
    internal static string DefaultProjectFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Aurora", "workspace1");

    private void RefreshProLayout()
    {
        var pro = HasProSizing && _historyExpanded;
        var width = WindowClientArea.ActualWidth > 0 ? WindowClientArea.ActualWidth : Width;
        var railWidth = 14 + ThrottleToggle.Width + (_throttleCollapsed ? 0 : 6 + Throttle.Width);
        var sidebar = pro && width >= 720 + railWidth;
        SidebarColumn.Width = new(sidebar ? 284 : 0);
        ProSidebar.Visibility = sidebar ? Visibility.Visible : Visibility.Collapsed;
        VariantPicker.Width = pro ? 380 : double.NaN;
        VariantPicker.HorizontalAlignment = pro ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        ProExit.Visibility = Visibility.Collapsed;
        ProConversationTitle.Visibility = pro && width >= 1000 ? Visibility.Visible : Visibility.Collapsed;
        ChatSurface.Padding = pro ? new Thickness(12, 8, 18, 16) : new Thickness(12, 1, 12, 1);
        HistoryPane.BorderThickness = pro ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        HistoryPane.Padding = pro ? new Thickness(34, 4, 34, 8) : new Thickness(0, 9, 0, 10);
        HistoryPane.MaxWidth = pro ? 980 : double.PositiveInfinity;
        Composer.MaxWidth = pro ? 820 : double.PositiveInfinity;
        Composer.Margin = pro ? new Thickness(24, 0, 24, 2) : new Thickness(0);
        Composer.Background = pro ? (Brush)FindResource("PanelSurface") : Brushes.Transparent;
        Composer.BorderThickness = pro ? new Thickness(1) : new Thickness(0);
        Composer.Padding = pro ? new Thickness(12, 10, 10, 7) : new Thickness(0);
        ComposerToolbar.Height = new(pro ? 36 : 0);
        ThrottleRail.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        Throttle.Visibility = _throttleCollapsed ? Visibility.Collapsed : Visibility.Visible;
        ThrottleRail.ColumnDefinitions[1].Width = new(_throttleCollapsed ? 0 : 6);
        var toggleName = _throttleCollapsed ? "展开思考强度" : "收起思考强度";
        ThrottleToggle.ToolTip = toggleName;
        System.Windows.Automation.AutomationProperties.SetName(ThrottleToggle, toggleName);
        ThrottleToggleGlyph.Data = Geometry.Parse(_throttleCollapsed ? "M 7,3 L 2,8 7,13" : "M 2,3 L 7,8 2,13");
        SendColumn.Width = new(pro ? 36 : (_historyExpanded ? 106 : 0));
        var approvalBar = (FrameworkElement)OneClickApproval.Parent;
        Grid.SetRow(approvalBar, pro ? ComposerGrid.RowDefinitions.Count - 1 : 0);
        Grid.SetColumn(approvalBar, pro ? 1 : 2);
        approvalBar.Height = pro ? double.NaN : 36;
        approvalBar.VerticalAlignment = pro ? VerticalAlignment.Stretch : VerticalAlignment.Bottom;
        OneClickApproval.Visibility = pro || _historyExpanded ? Visibility.Visible : Visibility.Collapsed;
        ProSend.Visibility = ProTaskStatus.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRow(MarkToggle, pro ? 2 : 0);
        MarkToggle.VerticalAlignment = pro ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        MarkToggle.Margin = pro ? new Thickness(0) : new Thickness(0, 0, 0, 4);
        MarkAlignment.Y = pro ? 0 : 3.28125;
        Grid.SetColumn(Request, pro ? 0 : 1); Grid.SetColumnSpan(Request, pro ? 3 : 1);
        MarkToggle.ToolTip = pro ? "旋转一圈" : null;
        Request.AcceptsReturn = pro;
        Request.Height = pro || _messageExpanded ? double.NaN : 36;
        Request.VerticalAlignment = pro ? VerticalAlignment.Stretch : VerticalAlignment.Bottom;
        ProTaskStatus.Text = string.IsNullOrWhiteSpace(Status.Text) ? "Aurora-pro" : Status.Text;
        var work = _newWorkTask ? null : _workFiles?.Snapshot;
        ProConversationTitle.Text = work?.Summary is { Length: > 0 } title ? title : "新任务";
        ChatSurface.Background = (Brush)FindResource(pro ? "ProSurface" : "InputSurface");
        if (_proProjectHub is not null) RefreshProjectLayout(pro);
    }
    private bool ProRequestRunning => _projectHub?.Active.IsBusy ?? (_request is not null);
    private void RefreshProSend()
    {
        var running = ProRequestRunning;
        Throttle.Synchronize(ActiveThinkingPreferences.Gear, running);
        ProSendArrow.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        ProStopGlyph.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        ProSend.ToolTip = running ? "停止" : "发送";
        System.Windows.Automation.AutomationProperties.SetName(ProSend, running ? "停止" : "发送");
    }
    private async void ProSend_OnClick(object sender, RoutedEventArgs e)
    {
        if (!ProRequestRunning) { await RunRequestAsync(Request.Text); return; }
        var draft = Request.Text;
        var session = _projectHub?.Active;
        await RunRequestAsync("取消");
        if (session is not null) { session.Draft = draft; ProjectUi(session.SaveDraft); }
        Request.Text = draft;
    }
    private void ProExit_OnClick(object sender, RoutedEventArgs e) => ExitProToLight(SystemParameters.ClientAreaAnimation);
    private void ProNewTask_OnClick(object sender, RoutedEventArgs e)
        => BeginNewTask();
    private void ProjectToggle_OnClick(object sender, RoutedEventArgs e) =>
        ProjectEntries.Visibility = ProjectEntries.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    private void ProjectMore_OnClick(object sender, RoutedEventArgs e)
    {
        ProjectActionsMenu.PlacementTarget = ProjectMore; ProjectActionsMenu.IsOpen = true;
    }
    private async void ProjectCommand_OnClick(object sender, RoutedEventArgs e)
    { if (sender is MenuItem { Tag: string command }) await RunRequestAsync(command); }
    private void CreateProject_OnClick(object sender, RoutedEventArgs e)
    {
        NewProjectFolder.Text = DefaultProjectFolder;
        CreateProjectOverlay.Visibility = Visibility.Visible;
        NewProjectFolder.Focus();
    }
    private void CancelCreateProject_OnClick(object sender, RoutedEventArgs e)
    {
        CreateProjectOverlay.Visibility = Visibility.Collapsed;
        Request.Focus();
    }
    private void ConfirmCreateProject_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = Path.GetFullPath(NewProjectFolder.Text.Trim());
            if (_projectHub is not null)
            {
                Aurora.Tools.NativeToolRuntime.ValidateProjectWorkspace(folder, App.ToolProtectedRoots().Concat(new[] { _gatewayDataRoot ?? "" }));
                _projectHub.AddProject(folder);
                CreateProjectOverlay.Visibility = Visibility.Collapsed; Request.Focus(); return;
            }
            Directory.CreateDirectory(folder);
            NewProjectFolder.Text = folder;
            ProjectNameText.Text = ProjectConversationStore.FolderName(folder);
            CreateProjectOverlay.Visibility = Visibility.Collapsed;
            Request.Focus();
        }
        catch (Exception error)
        {
            ShowExternalError("无法创建项目文件夹：" + error.Message);
            NewProjectFolder.Focus();
        }
    }
    private void BrowseProjectFolder_OnClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "选择项目文件夹", Multiselect = false };
        if (Directory.Exists(NewProjectFolder.Text)) picker.InitialDirectory = NewProjectFolder.Text;
        if (picker.ShowDialog(this) == true) NewProjectFolder.Text = picker.FolderName;
    }
    private void NewProjectFolder_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (NewProjectName is not null) NewProjectName.Text = ProjectConversationStore.FolderName(NewProjectFolder.Text);
    }
    private void CreateProjectOverlay_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CancelCreateProject_OnClick(sender, e); e.Handled = true; }
        else if (e.Key == Key.Enter) { ConfirmCreateProject_OnClick(sender, e); e.Handled = true; }
    }
}
