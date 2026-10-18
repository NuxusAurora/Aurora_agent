using System.Windows;
using System.Windows.Controls;

namespace ClearDesk.Desktop;

// Same account surface in both modes; credentials and actions remain owned by MainWindow.
public partial class AccountMenuView : UserControl
{
    internal event Action? Opened, SettingsRequested, QuotaRequested, AccountActionRequested, QuickUpdateRequested;
    public AccountMenuView() => InitializeComponent();
    internal void Update(string name, string identity, string quota, bool loggedIn, bool canChange)
    {
        AccountName.Text = name; AccountIdentity.Text = identity; QuotaText.Text = quota;
        AvatarLetters.Text = string.Concat(name.EnumerateRunes().Take(2).Select(rune => rune.ToString())).ToUpperInvariant();
        AccountAction.Content = loggedIn ? "退出登录" : "登录"; AccountAction.IsEnabled = canChange;
    }
    internal void CloseMenu() => AccountPopup.IsOpen = false;
    internal void UpdateAvailability(Version? version, bool enabled)
    {
        Width = version is null ? 34 : 72;
        QuickUpdateButton.Visibility = version is null ? Visibility.Collapsed : Visibility.Visible;
        QuickUpdateButton.IsEnabled = enabled;
        QuickUpdateButton.ToolTip = enabled ? $"下载 {version} 并重启" : "请先结束当前操作";
    }
    private void QuickUpdate_OnClick(object sender, RoutedEventArgs e) { CloseMenu(); QuickUpdateRequested?.Invoke(); }
    private void Avatar_OnClick(object sender, RoutedEventArgs e) { Opened?.Invoke(); AccountPopup.IsOpen = !AccountPopup.IsOpen; }
    private void Settings_OnClick(object sender, RoutedEventArgs e) { CloseMenu(); SettingsRequested?.Invoke(); }
    private void Quota_OnClick(object sender, RoutedEventArgs e) => QuotaRequested?.Invoke();
    private void Account_OnClick(object sender, RoutedEventArgs e) { CloseMenu(); AccountActionRequested?.Invoke(); }
}
