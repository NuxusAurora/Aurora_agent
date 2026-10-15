using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private ProjectConversationHub? _proProjectHub;
    // Light never routes input, transcript updates or delayed callbacks into Pro sessions.
    private ProjectConversationHub? _projectHub
    {
        get => SelectedVariant == AgentVariant.Pro ? _proProjectHub : null;
        set => _proProjectHub = value;
    }
    private bool _renderingProjectSession, _projectRefreshQueued, _closingProjectSessions;
    private string? _renderedProjectSession;
    private int _renderedHistoryCount;
    private bool _renderedSessionBusy;
    private bool _profileConnectionLoaded;
    private GatewaySettings? _profileConnection;
    private bool AnyRequestRunning => (_proProjectHub?.AnyBusy ?? false) || _request is not null;
    internal void BindProjectConversations(ProjectConversationHub hub)
    {
        _projectHub = hub;
        if (SelectedVariant == AgentVariant.Pro) _chatStore = null;
        SavingAgentMode += () =>
        {
            if (SelectedVariant == AgentVariant.Pro) { hub.Active.Draft = Request.Text; hub.Active.SaveDraft(); }
        };
        AgentModeChanged += mode =>
        {
            _renderedProjectSession = null;
            ProjectBrowser.CloseMenu(); LightAccountTop.CloseMenu(); LightAccountCompact.CloseMenu();
            if (mode == AgentVariant.Light) ProjectUi(hub.DiscardEmpty);
            if (mode == AgentVariant.Pro) { _chatStore = null; RenderProjectSession(); }
        };
        LegacySidebar.Visibility = Visibility.Collapsed; ProjectBrowser.Visibility = Visibility.Visible;
        hub.Changed += ProjectSession_OnChanged;
        ProjectBrowser.AddProjectRequested += () => CreateProject_OnClick(ProjectBrowser, new());
        ProjectBrowser.NewChatRequested += project => ProjectUi(() => hub.NewChat(project ?? hub.Active.Project.Id));
        ProjectBrowser.ChatSelected += id => ProjectUi(() => hub.Select(id));
        ProjectBrowser.RenameRequested += (id, title) => ProjectUi(() => hub.RenameChat(id, title));
        BindAccountMenu(ProjectBrowser.Account); BindAccountMenu(LightAccountTop); BindAccountMenu(LightAccountCompact);
        LightAccountTop.AccountPopup.Placement = LightAccountCompact.AccountPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        LightAccountTop.AccountPopup.VerticalOffset = LightAccountCompact.AccountPopup.VerticalOffset = -8;
        LightAccountTop.AccountPopup.HorizontalOffset = LightAccountCompact.AccountPopup.HorizontalOffset = -246;
        Request.TextChanged += ProjectDraft_OnTextChanged;
        IsVisibleChanged += (_, _) => { if (!IsVisible) { ProjectBrowser.CloseMenu(); LightAccountTop.CloseMenu(); LightAccountCompact.CloseMenu(); if (_projectHub is not null) ProjectUi(hub.Active.SaveDraft); } };
        Closed += (_, _) =>
        {
            Request.TextChanged -= ProjectDraft_OnTextChanged;
            hub.Changed -= ProjectSession_OnChanged;
            ProjectBrowser.StopMotion(); LightAccountTop.CloseMenu(); LightAccountCompact.CloseMenu(); hub.Dispose(); _projectHub = null;
        };
        RenderProjectSession();
        RefreshProLayout(); RefreshProjectAccount();
    }
    private void ProjectUi(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { ShowExternalError(error.Message); }
    }
    private void ProjectDraft_OnTextChanged(object sender, TextChangedEventArgs e)
    { if (!_renderingProjectSession && !ChangingAgentMode && _projectHub is not null) _projectHub.Active.Draft = Request.Text; }
    private void ProjectSession_OnChanged(ConversationSession? session, SessionChange change)
    {
        if (!Dispatcher.CheckAccess()) { _ = Dispatcher.BeginInvoke(() => ProjectSession_OnChanged(session, change)); return; }
        if (_messageClosed || _projectRefreshQueued) return;
        _projectRefreshQueued = true;
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            _projectRefreshQueued = false;
            if (!_messageClosed && _projectHub is not null) RenderProjectSession();
        }), DispatcherPriority.DataBind);
    }
    private void RenderProjectSession()
    {
        if (_projectHub is null || _messageClosed) return;
        var session = _projectHub.Active;
        var selectedChanged = _renderedProjectSession != session.Definition.Id;
        if (selectedChanged) { _workWindow?.Close(); _workWindow = null; }
        _planner = session.Planner; _workFiles = session.Work; _exportWork = session.Export;
        var atEnd = selectedChanged || !_historyExpanded || HistoryScroll.ScrollableHeight - HistoryScroll.VerticalOffset < 24;
        var history = session.History;
        if (selectedChanged || history.Count != _renderedHistoryCount)
        {
            EndActivity();
            if (selectedChanged) _chatHistory.Clear();
            foreach (var message in history.Skip(selectedChanged ? 0 : _renderedHistoryCount)) _chatHistory.Add(message);
            _renderedHistoryCount = history.Count;
        }
        _historyScrollToEnd |= atEnd;
        _renderingProjectSession = true;
        try { if (Request.Text != session.Draft) Request.Text = session.Draft; }
        finally { _renderingProjectSession = false; }
        AttachmentItems.ItemsSource = session.Attachments;
        Status.Text = session.Status;
        if (selectedChanged || _renderedSessionBusy != session.IsBusy)
        {
            ResetMark(); IsThinking = session.IsBusy;
            if (session.IsBusy) StartThinking();
        }
        _renderedSessionBusy = session.IsBusy; _renderedProjectSession = session.Definition.Id;
        if (session.IsBusy) ShowActivity(session.Status);
        else { EndActivity(); ClearFeedback(); ShowConversationWarning(); }
        ProjectBrowser.Update(_projectHub);
        RefreshProjectAccount(); RefreshAgentVariant(); RefreshProLayout();
        QueueMessageRefresh();
    }
    private void RefreshProjectLayout(bool pro)
    {
        LightAccountTop.Visibility = SelectedVariant == AgentVariant.Light ? Visibility.Visible : Visibility.Collapsed;
        LightAccountCompact.Visibility = SelectedVariant == AgentVariant.Light && !_historyExpanded ? Visibility.Visible : Visibility.Collapsed;
        ComposerGrid.ColumnDefinitions[0].Width = new(pro ? 72 : 36);
        AttachFiles.Margin = pro ? new Thickness(36, 0, 0, 0) : new Thickness(0);
        if (pro)
        {
            System.Windows.Automation.AutomationProperties.SetName(MarkToggle, "最小化 Aurora");
            System.Windows.Automation.AutomationProperties.SetHelpText(MarkToggle, "任务运行时显示旋转状态；点击使用 Windows 原生最小化。");
        }
        if (_projectHub is null)
        {
            if (_proProjectHub is not null)
            {
                AttachFiles.Visibility = AttachmentItems.Visibility = Visibility.Collapsed;
                MarkToggle.Visibility = Visibility.Visible; MoreFunctions.Visibility = Visibility.Collapsed;
                VariantPicker.ColumnDefinitions[2].Width = new(0); VariantPicker.ColumnDefinitions[3].Width = new(36);
                SendColumn.Width = new(_historyExpanded ? 130 : 36);
                MoreFunctions.Content = "设置";
                RefreshProjectAccount();
            }
            return;
        }
        var session = _projectHub.Active;
        AttachFiles.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        MarkToggle.Visibility = Visibility.Visible;
        AttachmentItems.Visibility = pro && session.Attachments.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Narrow Pro and expanded Light keep a settings fallback when the avatar sidebar is absent.
        MoreFunctions.Content = "设置";
        var avatarVisible = pro && ProSidebar.Visibility == Visibility.Visible;
        MoreFunctions.Visibility = avatarVisible ? Visibility.Collapsed : Visibility.Visible;
        VariantPicker.ColumnDefinitions[2].Width = new(avatarVisible ? 0 : 74);
        VariantPicker.ColumnDefinitions[3].Width = new(0);
        VariantPicker.Width = pro ? (avatarVisible ? 280 : 354) : double.NaN;
        ProConversationTitle.Text = session.Definition.Title;
        ProTaskStatus.Text = session.Status;
        WorkResults.IsEnabled = session.Work is not null;
    }
    private async Task<(ActionPlan? Plan, ExecutionReport? Report)> RunProjectRequestAsync(string text)
    {
        if (_projectHub is null) return (null, null);
        if (_recoveryOpen || _connectionWindow is not null || _closingProjectSessions)
        { ShowExternalError("请先关闭账号或恢复窗口。"); return (null, null); }
        CompleteStartupMotion(false); DismissStartupWelcome(); StopTypingMotion();
        try { return await _projectHub.RunActiveAsync(text, UserDisplayName); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        { ShowExternalError(error.Message); return (null, null); }
        finally { if (!_messageClosed) _ = RefreshTokenReminderAsync(); }
    }
    private async Task CloseProjectSessionsAsync()
    {
        if (_closingProjectSessions || _projectHub is null) return;
        _closingProjectSessions = true;
        try
        {
            _projectHub.Active.Draft = Request.Text; _projectHub.Active.SaveDraft(); await _projectHub.StopAsync();
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
        catch (Exception error) { _closingProjectSessions = false; ShowExternalError("部分对话尚未保存：" + error.Message); }
    }
    private void AttachFiles_OnClick(object sender, RoutedEventArgs e)
    {
        if (_projectHub is null) return;
        var session = _projectHub.Active;
        var picker = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "添加文件", CheckFileExists = true };
        if (picker.ShowDialog(this) != true) return;
        ProjectUi(() => { foreach (var file in picker.FileNames) session.AddAttachment(file); });
    }
    private void RemoveAttachment_OnClick(object sender, RoutedEventArgs e)
    {
        if (_projectHub is not null && sender is Button { Tag: string id }) ProjectUi(() => _projectHub.Active.RemoveAttachment(id));
    }
    private void BindAccountMenu(AccountMenuView view)
    {
        view.Opened += RefreshProjectAccount;
        view.SettingsRequested += () =>
        {
            MoreFunctionsMenu.PlacementTarget = view.AvatarButton;
            MoreFunctionsMenu.HorizontalOffset = 0; MoreFunctionsMenu.IsOpen = true;
        };
        view.QuotaRequested += async () => { await RefreshTokenReminderAsync(); RefreshProjectAccount(); };
        view.AccountActionRequested += ProjectAccountAction;
    }
    private void RefreshProjectAccount()
    {
        if (_proProjectHub is null) return;
        if (!_profileConnectionLoaded)
        {
            try { _profileConnection = _gatewayDataRoot is null ? null : GatewaySettings.Load(_gatewayDataRoot); }
            catch (InvalidOperationException) { _profileConnection = null; }
            _profileConnectionLoaded = true;
        }
        var quota = _tokenReminderQuota;
        var remaining = quota is null ? "尚未读取" : Math.Max(0, quota.TokenLimit - quota.UsedTokens - quota.ReservedTokens).ToString("N0") + " Token";
        foreach (var view in new[] { ProjectBrowser.Account, LightAccountTop, LightAccountCompact })
            view.Update(UserDisplayName, _loginName ?? (_profileConnection is not null ? "API key" : "未登录"),
                remaining, _profileConnection is not null, !AnyRequestRunning && !_recoveryOpen);
    }
    private async void ProjectAccountAction()
    {
        try
        {
            var dialog = OpenGatewayConnection();
            if (dialog is null || _gatewayDataRoot is null || GatewaySettings.Load(_gatewayDataRoot) is null) return;
            await dialog.DisconnectAsync();
            if (!_messageClosed && GatewaySettings.Load(_gatewayDataRoot) is null) dialog.Close();
            RefreshProjectAccount();
        }
        catch (InvalidOperationException error) { ShowExternalError(error.Message); }
    }
    internal void ShowConversationToolRisk(string? conversationId, string text)
    {
        if (_projectHub is not null && conversationId is not null)
        {
            var session = _projectHub.Get(conversationId);
            session.Append("风险提示", text);
            ShowFeedback(session.Project.Name + " · " + session.Definition.Title + "：" + text);
        }
        else ShowToolRisk(text);
    }
}
