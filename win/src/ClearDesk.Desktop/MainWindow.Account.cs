using System.Windows;
namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private bool _accountBound;
    private bool _profileConnectionLoaded;
    private GatewaySettings? _profileConnection;
    private bool AnyRequestRunning => _request is not null;
    internal void BindLightAccount()
    {
        _accountBound = true;
        BindAccountMenu(LightAccountTop); BindAccountMenu(LightAccountCompact);
        foreach (var view in new[] { LightAccountTop, LightAccountCompact })
        {
            view.AccountPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            view.AccountPopup.VerticalOffset = -8; view.AccountPopup.HorizontalOffset = -246;
        }
        IsVisibleChanged += (_, _) => { if (!IsVisible) CloseAccountMenus(); };
        Closed += (_, _) => CloseAccountMenus();
        RefreshLightLayout(); RefreshAccount();
    }
    private void CloseAccountMenus() { LightAccountTop.CloseMenu(); LightAccountCompact.CloseMenu(); }
    internal void ShowConversationToolRisk(string? conversationId, string text) => ShowToolRisk(text);
    private void BindAccountMenu(AccountMenuView view)
    {
        view.Opened += RefreshAccount;
        view.SettingsRequested += () =>
        {
            MoreFunctionsMenu.PlacementTarget = view.AvatarButton;
            MoreFunctionsMenu.HorizontalOffset = 0; MoreFunctionsMenu.IsOpen = true;
        };
        view.QuotaRequested += async () => { await RefreshTokenReminderAsync(); RefreshAccount(); };
        view.AccountActionRequested += AccountAction;
    }
    private void RefreshAccount()
    {
        if (!_profileConnectionLoaded)
        {
            try { _profileConnection = _gatewayDataRoot is null ? null : GatewaySettings.Load(_gatewayDataRoot); }
            catch (InvalidOperationException) { _profileConnection = null; }
            _profileConnectionLoaded = true;
        }
        var quota = _tokenReminderQuota;
        var remaining = quota is null ? "尚未读取" : Math.Max(0, quota.TokenLimit - quota.UsedTokens - quota.ReservedTokens).ToString("N0") + " Token";
        foreach (var view in new[] { LightAccountTop, LightAccountCompact })
            view.Update(UserDisplayName, _loginName ?? (_profileConnection is not null ? "API key" : "未登录"),
                remaining, _profileConnection is not null, !AnyRequestRunning && !_recoveryOpen);
    }
    private async void AccountAction()
    {
        try
        {
            var dialog = OpenGatewayConnection();
            if (dialog is null || _gatewayDataRoot is null || GatewaySettings.Load(_gatewayDataRoot) is null) return;
            await dialog.DisconnectAsync();
            if (!_messageClosed && GatewaySettings.Load(_gatewayDataRoot) is null) dialog.Close();
            RefreshAccount();
        }
        catch (InvalidOperationException error) { ShowExternalError(error.Message); }
    }
}
