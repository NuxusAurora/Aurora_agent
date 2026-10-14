using System.Windows;
using Aurora.Recovery;

namespace ClearDesk.Desktop;

public partial class RecoveryWindow : Window
{
    private readonly RecoveryJournal _recovery;
    private readonly CancellationTokenSource _closing = new();
    private readonly Action _reload;
    private bool _running, _reloadNeeded;
    internal RecoveryWindow(RecoveryJournal recovery, string? username, Action reload)
    {
        InitializeComponent(); _recovery = recovery; _reload = reload;
        var summary = recovery.Summary;
        SummaryText.Text = $"可恢复 {summary.Recoverable} 项 · 未确认 {summary.Unconfirmed} 项 · 无法保证撤销 {summary.Irreversible} 项";
        AccountText.Text = username is null ? "请先登录客户端账号" : "输入客户端账号「" + username + "」的密码";
        Restore.IsEnabled = Password.IsEnabled = username is not null;
        StatusText.Text = "";
        Loaded += (_, _) => Password.Focus();
        Closing += (_, e) => { Password.Clear(); if (_running) { e.Cancel = true; _closing.Cancel(); StatusText.Text = "正在停止…"; } };
        Closed += (_, _) => { Password.Clear(); _closing.Dispose(); if (_reloadNeeded) _reload(); };
    }
    private async void Restore_OnClick(object sender, RoutedEventArgs e)
    {
        if (_running) return;
        var password = Password.Password; Password.Clear();
        if (password.Length == 0) { StatusText.Text = "请输入当前客户端账号的密码。"; return; }
        _running = true; Restore.IsEnabled = Password.IsEnabled = false; StatusText.Text = "正在验证客户端密码并恢复…";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            // Kernel performs verification, then reverse replay. Password is never given to the planner.
            var report = await _recovery.RestoreAllAsync(password, deadline.Token);
            Results.ItemsSource = report.Remaining;
            StatusText.Text = $"已恢复 {report.Restored} 项 · 保留 {report.Remaining.Length} 项";
            _reloadNeeded = true; Dismiss.Content = "关闭并重载";
        }
        catch (OperationCanceledException) { StatusText.Text = "恢复已停止"; _reloadNeeded = true; Dismiss.Content = "关闭并重载"; }
        catch (RecoveryAuthenticationException error) { StatusText.Text = "验证未通过：" + error.Message; }
        catch (Exception error) { StatusText.Text = "恢复未完成：" + error.Message; _reloadNeeded = true; Dismiss.Content = "关闭并重载"; }
        finally
        {
            password = string.Empty; _running = false;
            Password.IsEnabled = Restore.IsEnabled = !_closing.IsCancellationRequested && !_reloadNeeded;
            if (_closing.IsCancellationRequested) Close();
        }
    }
    private void Dismiss_OnClick(object sender, RoutedEventArgs e) => Close();
}
