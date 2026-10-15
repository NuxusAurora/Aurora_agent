using System.Windows;
using System.Windows.Controls;

namespace ClearDesk.Desktop;

// Same account surface in both modes; credentials and actions remain owned by MainWindow.
public partial class AccountMenuView : UserControl
{
    internal event Action? Opened, SettingsRequested, QuotaRequested, AccountActionRequested;
    public AccountMenuView() => InitializeComponent();
    internal void Update(string name, string identity, string quota, bool loggedIn, bool canChange)
    {
        AccountName.Text = name; AccountIdentity.Text = identity; QuotaText.Text = quota;
        AvatarLetters.Text = string.Concat(name.EnumerateRunes().Take(2).Select(rune => rune.ToString())).ToUpperInvariant();
        AccountAction.Content = loggedIn ? "退出登录" : "登录"; AccountAction.IsEnabled = canChange;
    }
    internal void CloseMenu() => AccountPopup.IsOpen = false;
    private void Avatar_OnClick(object sender, RoutedEventArgs e) { Opened?.Invoke(); AccountPopup.IsOpen = !AccountPopup.IsOpen; }
    private void Settings_OnClick(object sender, RoutedEventArgs e) { CloseMenu(); SettingsRequested?.Invoke(); }
    private void Quota_OnClick(object sender, RoutedEventArgs e) => QuotaRequested?.Invoke();
    private void Account_OnClick(object sender, RoutedEventArgs e) { CloseMenu(); AccountActionRequested?.Invoke(); }
}
