using System.Windows;
using System.Windows.Data;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private string? _gatewayDataRoot;
    private Func<GatewaySettings?, IPlanner>? _createConnectionPlanner;
    private Func<Uri, CancellationToken, Task<AccountLoginReply>>? _loginConnection;
    private Func<GatewaySettings, CancellationToken, Task>? _logoutConnection;
    private Func<GatewaySettings, CancellationToken, Task<TokenInfo>>? _inspectKey;
    private GatewayConnectionWindow? _connectionWindow;
    private Action<GatewaySettings?>? _connectionPublished;

    internal void BindGatewayConnection(string dataRoot, Func<GatewaySettings?, IPlanner> createPlanner,
        Func<Uri, CancellationToken, Task<AccountLoginReply>>? login = null,
        Func<GatewaySettings, CancellationToken, Task>? logout = null,
        Func<GatewaySettings, CancellationToken, Task<TokenInfo>>? inspectKey = null,
        Action<GatewaySettings?>? connectionPublished = null)
    {
        _gatewayDataRoot = dataRoot; _createConnectionPlanner = createPlanner; _loginConnection = login; _logoutConnection = logout; _inspectKey = inspectKey;
        _connectionPublished = connectionPublished;
        Closed += (_, _) =>
        {
            _connectionWindow?.Close(); _connectionWindow = null;
            _createConnectionPlanner = null; _loginConnection = null; _logoutConnection = null; _inspectKey = null;
            _connectionPublished = null;
        };
        RefreshGatewayConnection();
    }
    private void RefreshGatewayConnection()
    {
        if (TokenSettings is null || TokenSettingsMenu is null) return;
        TokenSettings.IsEnabled = TokenSettingsMenu.IsEnabled = _createConnectionPlanner is not null && !IsBusy && !AnyRequestRunning;
    }
    private void TokenSettings_OnClick(object sender, RoutedEventArgs e) => OpenGatewayConnection();
    internal GatewayConnectionWindow? OpenGatewayConnection(bool startLogin = false)
    {
        if (IsBusy || AnyRequestRunning || _messageClosed || _gatewayDataRoot is null || _createConnectionPlanner is null) return null;
        if (_connectionWindow is not null) { _connectionWindow.Activate(); return _connectionWindow; }
        GatewaySettings? settings = null;
        var error = "";
        try { settings = GatewaySettings.Load(_gatewayDataRoot); }
        catch (InvalidOperationException failure) { error = failure.Message; }
        var dialog = new GatewayConnectionWindow(settings, ApplyGatewayConnection, error, _loginConnection, _logoutConnection, startLogin, _inspectKey);
        dialog.Owner = this;
        dialog.SetBinding(Window.TopmostProperty, new Binding(nameof(Topmost)) { Source = this, Mode = BindingMode.OneWay });
        _connectionWindow = dialog;
        dialog.Closed += (_, _) =>
        {
            BindingOperations.ClearBinding(dialog, Window.TopmostProperty);
            _connectionWindow = null; if (!_messageClosed) Request.Focus();
        };
        dialog.Show();
        return dialog;
    }
    internal void ApplyGatewayConnection(GatewaySettings? settings)
    {
        if (IsBusy || AnyRequestRunning || _messageClosed || _gatewayDataRoot is null || _createConnectionPlanner is null)
            throw new InvalidOperationException("请等当前请求结束后再更换连接。");
        // Construct first, commit credentials second, publish the planner last.
        // Failed validation/storage never changes the active planner.
        var planner = _createConnectionPlanner(settings);
        GatewaySettings.Save(_gatewayDataRoot, settings);
        if (planner is not null) _planner = planner;
        _profileConnection = settings; _profileConnectionLoaded = true;
        ApplyPersonalization(settings?.Username);
        ResetTokenReminder();
        ClearFeedback(); ShowConversationWarning();
        _connectionPublished?.Invoke(settings);
    }
}

// A broken configured connection must remain repairable without silently using another service.
internal sealed class UnavailableGatewayPlanner(string message) : IPlanner
{
    public string ConversationWarning => message;
    public Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        => Task.FromException<ActionPlan>(new InvalidOperationException(message));
}
