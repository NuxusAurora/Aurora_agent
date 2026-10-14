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
    internal bool MoreGestureClean => !_ignoreMoreGestureClick;
    private int _moreGestureTimestamp;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetMessageTime();

    private void GuardMoreGesture()
    {
        ClearMoreGesture();
        if (_messageClosed || Mouse.LeftButton != MouseButtonState.Pressed ||
            !new Rect(0, 0, MoreFunctions.ActualWidth, MoreFunctions.ActualHeight).Contains(Mouse.GetPosition(MoreFunctions))) return;
        _ignoreMoreGestureClick = true;
        _moreGestureTimestamp = GetMessageTime();
        InputManager.Current.PreProcessInput += MoreGestureStarting;
        InputManager.Current.PostProcessInput += MoreGestureFinished;
        Closed += MoreGestureWindowClosed;
    }
    private void MoreGestureStarting(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is KeyEventArgs) { ClearMoreGesture(); return; }
        if (e.StagingItem.Input is MouseButtonEventArgs { ChangedButton: MouseButton.Left, ButtonState: MouseButtonState.Pressed } press &&
            press.Timestamp != _moreGestureTimestamp) ClearMoreGesture();
    }
    private void MoreGestureFinished(object sender, ProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is MouseButtonEventArgs { ChangedButton: MouseButton.Left, ButtonState: MouseButtonState.Released }) ClearMoreGesture();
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
            MoreFunctionsMenu.IsOpen = false;
            _updateWindow?.Close(); _updateWindow = null;
            _restartApplication = null; _createUpdateWindow = null;
        };
        RefreshMoreFunctions();
    }
    private void RefreshMoreFunctions()
    {
        if (MoreFunctionsMenu is null) return;
        RefreshToolApproval();
        PersonalizationSettings.IsEnabled = _personalization is not null && !IsBusy && _connectionWindow is null && _personalizationWindow is null;
        RecoverySettings.IsEnabled = RecoveryMenu.IsEnabled = _recovery is not null && !IsBusy && _connectionWindow is null;
        RestartApplication.IsEnabled = _restartApplication is not null && !_recoveryOpen && _updateWindow is null && !_applicationActionPending;
        UpdateApplication.IsEnabled = _createUpdateWindow is not null && !IsBusy && _connectionWindow is null;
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
    { RefreshGatewayConnection(); RefreshMoreFunctions(); }
    private void MoreFunctionsMenu_OnClosed(object sender, RoutedEventArgs e)
    { GuardMoreGesture(); if (!_messageClosed && _connectionWindow is null && _updateWindow is null) Request.Focus(); }
    private void CloseApplication_OnClick(object sender, RoutedEventArgs e)
    { if (_applicationActionPending) return; _applicationActionPending = true; Close(); }
    private void RestartApplication_OnClick(object sender, RoutedEventArgs e)
    {
        if (_restartApplication is null || _recoveryOpen || _updateWindow is not null || _applicationActionPending) return;
        try { _applicationActionPending = true; _restartApplication(); Close(); RefreshMoreFunctions(); }
        catch (Exception error) { _applicationActionPending = false; ShowExternalError("无法重启：" + error.Message); RefreshMoreFunctions(); }
    }
    private void UpdateApplication_OnClick(object sender, RoutedEventArgs e)
    {
        if (IsBusy || _connectionWindow is not null || _createUpdateWindow is null) return;
        if (_updateWindow is not null) { _updateWindow.Activate(); return; }
        try
        {
            _updateWindow = _createUpdateWindow();
            _updateWindow.Owner = this;
            _updateWindow.ShowDialog();
        }
        catch (Exception error) { ShowExternalError("无法检查更新：" + error.Message); }
        finally { _updateWindow = null; RefreshMoreFunctions(); }
    }
}
