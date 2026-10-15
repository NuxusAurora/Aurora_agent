using System.Windows;
using System.ComponentModel;
using System.IO;
using Aurora.Recovery;

namespace ClearDesk.Desktop;

public partial class RecoveryWindow : Window
{
    private readonly RecoveryJournal _recovery;
    private readonly CancellationTokenSource _closing = new();
    private readonly Action _reload;
    private readonly RecoverySelection[] _choices;
    private readonly bool _hasAccount;
    private bool _running, _reloadNeeded;
    internal RecoveryWindow(RecoveryJournal recovery, string? username, Action reload)
    {
        InitializeComponent(); _recovery = recovery; _reload = reload;
        _hasAccount = username is not null;
        _choices = recovery.Choices.OrderByDescending(choice => choice.CanRestore).Select(choice => new RecoverySelection(choice, UpdateControls)).ToArray();
        Choices.ItemsSource = _choices;
        var summary = recovery.Summary;
        SummaryText.Text = $"可恢复 {summary.Recoverable} 项 · 未确认 {summary.Unconfirmed} 项 · 无法保证撤销 {summary.Irreversible} 项";
        AccountText.Text = username is null ? "请先登录Aurora空间账号" : "输入空间账号「" + username + "」的密码";
        StatusText.Text = _choices.Any(choice => choice.CanRestore) ? "" : "暂无可恢复项";
        UpdateControls();
        Loaded += (_, _) => Password.Focus();
        Closing += (_, e) => { Password.Clear(); if (_running) { e.Cancel = true; _closing.Cancel(); StatusText.Text = "正在停止…"; } };
        Closed += (_, _) => { Password.Clear(); _closing.Dispose(); if (_reloadNeeded) _reload(); };
    }
    private void Restore_OnClick(object sender, RoutedEventArgs e) => StartRestore(all: false);
    private void RestoreAll_OnClick(object sender, RoutedEventArgs e) => StartRestore(all: true);
    private void UpdateControls()
    {
        var ready = _hasAccount && !_running && !_reloadNeeded && !_closing.IsCancellationRequested;
        var selected = _choices.Count(choice => choice.IsSelected);
        SelectionText.Text = $"已选 {selected} 项";
        Restore.IsEnabled = ready && selected > 0;
        RestoreAll.IsEnabled = Password.IsEnabled = ready && _choices.Any(choice => choice.CanRestore);
        Choices.IsEnabled = ready;
    }
    private async void StartRestore(bool all)
    {
        if (_running || _reloadNeeded || !_hasAccount || _closing.IsCancellationRequested) return;
        var selected = _choices.Where(choice => choice.IsSelected).Select(choice => choice.Target).ToArray();
        if (all ? !_choices.Any(choice => choice.CanRestore) : selected.Length == 0) { StatusText.Text = "请选择恢复项目"; return; }
        var password = Password.Password; Password.Clear();
        if (password.Length == 0) { StatusText.Text = "请输入当前Aurora空间账号的密码。"; return; }
        _running = true; UpdateControls(); StatusText.Text = "正在验证空间账号密码并恢复…";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            // Kernel performs verification, then reverse replay. Password is never given to the planner.
            var report = all
                ? await _recovery.RestoreAllAsync(password, deadline.Token)
                : await _recovery.RestoreSelectedAsync(password, selected, deadline.Token);
            Results.ItemsSource = report.Remaining;
            SelectionPanel.Visibility = Visibility.Collapsed; Results.Visibility = Visibility.Visible;
            StatusText.Text = $"已恢复 {report.Restored} 条 · 保留 {report.Remaining.Length} 条";
            _reloadNeeded = true; Dismiss.Content = "关闭并重载";
        }
        catch (OperationCanceledException) { StatusText.Text = "恢复已停止"; _reloadNeeded = true; Dismiss.Content = "关闭并重载"; }
        catch (RecoveryAuthenticationException error) { StatusText.Text = "验证未通过：" + error.Message; }
        catch (Exception error) { StatusText.Text = "恢复未完成：" + error.Message; _reloadNeeded = true; Dismiss.Content = "关闭并重载"; }
        finally
        {
            password = string.Empty; _running = false;
            UpdateControls();
            if (_closing.IsCancellationRequested) Close();
        }
    }
    private void Dismiss_OnClick(object sender, RoutedEventArgs e) => Close();
}

// Selection is transient view state. The journal owns target identity and replay.
internal sealed class RecoverySelection(RecoveryChoice choice, Action changed) : INotifyPropertyChanged
{
    public string Target => choice.Target;
    public bool CanRestore => choice.CanRestore;
    public string Label => choice.Target switch
    {
        "settings:desktop" => "桌面配置",
        "icons:desktop" => "桌面图标",
        "wallpaper:desktop" => "壁纸",
        _ when choice.Target.StartsWith("file:", StringComparison.Ordinal) =>
            Path.GetFileName(choice.Target[5..]) == "agent-variant.txt" ? "Aurora 模式" : Path.GetFileName(choice.Target[5..]),
        _ => choice.Label.Split('：')[0]
    };
    public string TargetText => choice.Target.StartsWith("file:", StringComparison.Ordinal) ? choice.Target[5..] : "";
    public string Status => !CanRestore ? "无法撤销" : $"{choice.Records} 条记录" + (choice.Unconfirmed > 0 ? $" · 未确认 {choice.Unconfirmed} 条" : "");
    private bool _selected;
    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (!CanRestore || _selected == value) return;
            _selected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); changed();
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
