using System.Windows;
using System.Windows.Input;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private Action? _restartApplication;
    private Func<UpdateWindow>? _createUpdateWindow;
    private UpdateWindow? _updateWindow;
    private bool _applicationActionPending;
    private bool _ignoreMoreGestureClick;
    private bool _moreMenuInputListening;
    internal bool MoreGestureClean => !_ignoreMoreGestureClick;
    private int _moreGestureTimestamp;

    private bool IsPointerOverMoreFunctions()
        => new Rect(0, 0, MoreFunctions.ActualWidth, MoreFunctions.ActualHeight).Contains(Mouse.GetPosition(MoreFunctions));
    private void ListenForMoreMenuInput()
    {
        if (_moreMenuInputListening) return;
        _moreMenuInputListening = true;
        InputManager.Current.PreProcessInput += MoreMenuInputStarting;
    }
    private void StopListeningForMoreMenuInput()
    {
        if (!_moreMenuInputListening) return;
        _moreMenuInputListening = false;
        InputManager.Current.PreProcessInput -= MoreMenuInputStarting;
    }
    private void MoreMenuInputStarting(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is MouseButtonEventArgs { ChangedButton: MouseButton.Left, ButtonState: MouseButtonState.Pressed } press &&
            press.RoutedEvent == Mouse.PreviewMouseDownEvent && IsPointerOverMoreFunctions()) GuardMoreGesture(press.Timestamp);
    }
    private void GuardMoreGesture(int timestamp)
    {
        ClearMoreGesture();
        if (_messageClosed) return;
        _ignoreMoreGestureClick = true;
        _moreGestureTimestamp = timestamp;
        InputManager.Current.PreProcessInput += MoreGestureStarting;
        InputManager.Current.PostProcessInput += MoreGestureFinished;
        Closed += MoreGestureWindowClosed;
    }
    private void MoreGestureStarting(object sender, PreProcessInputEventArgs e)
    {
        // A new press clears a guard left by a release outside this app.
        if (e.StagingItem.Input is KeyEventArgs) { ClearMoreGesture(); return; }
        if (e.StagingItem.Input is MouseButtonEventArgs { ChangedButton: MouseButton.Left, ButtonState: MouseButtonState.Pressed } press &&
            press.Timestamp != _moreGestureTimestamp) ClearMoreGesture();
    }
    private void MoreGestureFinished(object sender, ProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is MouseButtonEventArgs { ChangedButton: MouseButton.Left, ButtonState: MouseButtonState.Released } release &&
            release.RoutedEvent == Mouse.MouseUpEvent) ClearMoreGesture();
    }
    private void MoreGestureWindowClosed(object? sender, EventArgs e) => ClearMoreGesture();
    private void ClearMoreGesture()
    {
        _ignoreMoreGestureClick = false;
        InputManager.Current.PreProcessInput -= MoreGestureStarting;
        InputManager.Current.PostProcessInput -= MoreGestureFinished;
        Closed -= MoreGestureWindowClosed;
    }

    internal void BindApplicationActions(Action restart, Func<UpdateWindow> updates)
    {
        _restartApplication = restart; _createUpdateWindow = updates;
        Closed += (_, _) =>
        {
            StopListeningForMoreMenuInput();
            ClearMoreGesture();
            MoreFunctionsMenu.IsOpen = false;
            _updateWindow?.Close(); _updateWindow = null;
            _restartApplication = null; _createUpdateWindow = null;
        };
        RefreshMoreFunctions();
    }
    private void RefreshMoreFunctions()
    {
        if (MoreFunctionsMenu is null) return;
        RefreshWindowPin();
        RefreshToolApproval();
        PersonalizationSettings.IsEnabled = _personalization is not null && !IsBusy && !AnyRequestRunning && _connectionWindow is null && _personalizationWindow is null;
        RecoverySettings.IsEnabled = RecoveryMenu.IsEnabled = _recovery is not null && !IsBusy && !AnyRequestRunning && _connectionWindow is null;
        RestartApplication.IsEnabled = _restartApplication is not null && !_recoveryOpen && _updateWindow is null && !_applicationActionPending;
        UpdateApplication.IsEnabled = _createUpdateWindow is not null && !IsBusy && !AnyRequestRunning && _connectionWindow is null;
        RefreshQuickUpdate();
    }
    private void MoreFunctions_OnClick(object sender, RoutedEventArgs e)
    {
        if (_ignoreMoreGestureClick) return;
        if (MoreFunctionsMenu.IsOpen) { MoreFunctionsMenu.IsOpen = false; return; }
        MoreFunctionsMenu.PlacementTarget = MoreFunctions;
        MoreFunctionsMenu.HorizontalOffset = MoreFunctions.ActualWidth - MoreFunctionsMenu.MinWidth;
        MoreFunctionsMenu.IsOpen = true;
    }
    private void MoreFunctionsMenu_OnOpened(object sender, RoutedEventArgs e)
    { ListenForMoreMenuInput(); RefreshGatewayConnection(); RefreshMoreFunctions(); }
    private void MoreFunctionsMenu_OnClosed(object sender, RoutedEventArgs e)
    { StopListeningForMoreMenuInput(); if (!_messageClosed && _connectionWindow is null && _updateWindow is null) Request.Focus(); }
    private void CloseApplication_OnClick(object sender, RoutedEventArgs e)
    { if (_applicationActionPending) return; _applicationActionPending = true; Close(); }
    private void RestartApplication_OnClick(object sender, RoutedEventArgs e)
    {
        if (_restartApplication is null || _recoveryOpen || _updateWindow is not null || _applicationActionPending) return;
        try { _applicationActionPending = true; _restartApplication(); Close(); RefreshMoreFunctions(); }
        catch (Exception error) { _applicationActionPending = false; ShowExternalError("无法重启：" + error.Message); RefreshMoreFunctions(); }
    }
    private void UpdateApplication_OnClick(object sender, RoutedEventArgs e)
        => OpenUpdateWindow(null);
    private bool OpenUpdateWindow(ClientRelease? quickRelease, bool throwOnFailure = false)
    {
        if (IsBusy || AnyRequestRunning || _connectionWindow is not null || _personalizationWindow is not null || _applicationActionPending || _createUpdateWindow is null || _messageClosed) return false;
        if (_updateWindow is not null) { _updateWindow.Activate(); return false; }
        UpdateWindow? opened = null;
        try
        {
            _updateWindow = opened = _createUpdateWindow();
            _updateWindow.ReleaseChecked += PublishUpdateAvailability;
            if (quickRelease is not null) _updateWindow.PrepareQuickInstall(quickRelease);
            _updateWindow.Owner = this;
            RefreshMoreFunctions();
            _updateWindow.ShowDialog();
            return true;
        }
        catch (Exception error) { if (throwOnFailure) throw; ShowExternalError("无法检查更新：" + error.Message); return false; }
        finally
        {
            if (opened is not null) opened.ReleaseChecked -= PublishUpdateAvailability;
            _updateWindow = null; RefreshMoreFunctions();
        }
    }
}
