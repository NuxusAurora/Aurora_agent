using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Aurora.Work;
using Microsoft.Win32;

namespace ClearDesk.Desktop;

public partial class WorkWindow : Window
{
    internal sealed record ArtifactRow(string Id, string Label, string Status);
    private readonly WorkWorkspace _work;
    private readonly Func<string, string, CancellationToken, Task> _export;
    private readonly Func<string, Task> _command;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _timer;
    private WorkSnapshot? _displayed;
    private bool _saving;
    private bool _closed;
    private string _lastSnapshot = "";
    public WorkWindow(WorkWorkspace work, Func<string, string, CancellationToken, Task> export, Func<string, Task> command)
    {
        InitializeComponent(); _work = work; _export = export; _command = command;
        MaxHeight = SystemParameters.WorkArea.Height; MaxWidth = SystemParameters.WorkArea.Width;
        _timer = new(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher);
        Closed += (_, _) => { _closed = true; _timer.Stop(); _lifetime.Cancel(); _lifetime.Dispose(); };
        Refresh();
    }
    internal void BindSize(WindowSizePreferences preferences)
    {
        var area = SystemParameters.WorkArea;
        var size = preferences.For(area, MinWidth, MinHeight);
        Width = size.Width; Height = size.Height; Left = area.Left + (area.Width - Width) / 2; Top = area.Top + (area.Height - Height) / 2;
        Closed += (_, _) =>
        {
            try { if (WindowState == WindowState.Normal) preferences.Save(new(ActualWidth, ActualHeight), SystemParameters.WorkArea); }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { }
        };
    }
    internal void Refresh()
    {
        var snapshot = _work.Snapshot;
        if (_closed) return;
        var serialized = OfficeJson.Write(snapshot);
        if (serialized == _lastSnapshot) return;
        _lastSnapshot = serialized;
        var selected = (Artifacts.SelectedItem as ArtifactRow)?.Id;
        _displayed = snapshot;
        Goal.Text = snapshot?.Summary is { Length: > 0 } summary ? summary : "没有工作任务";
        TaskState.Text = snapshot?.Status switch { "completed" => "已完成", "cancelled" => "已取消", "paused" => "已暂停", "waiting" => "等你补充", "interrupted" => "执行中断", "running" => "执行中", _ => "待开始" };
        Stages.ItemsSource = snapshot?.Stages.Select((s, i) => (i + 1) + ". " + s.Name + " · " + (s.Status switch { "done" => "完成", "running" => "进行中", "waiting" => "等待", _ => "待执行" }) + (s.Note.Length == 0 ? "" : " · " + s.Note)).ToArray();
        Artifacts.ItemsSource = snapshot?.Artifacts.Reverse().Select(a => new ArtifactRow(a.Id, a.Name + " · " + a.Format.ToUpperInvariant() + " · v" + a.Version,
            (a.Reviewed ? "内容已核对" : "待核对") + " · " + (a.LayoutVerified ? "版面已核对" : "版面待核对") + " · " + Math.Max(1, a.Bytes / 1024) + " KB")).ToArray();
        if (selected is not null) Artifacts.SelectedItem = Artifacts.Items.OfType<ArtifactRow>().FirstOrDefault(a => a.Id == selected);
        Enable();
    }
    private void Enable() => Preview.IsEnabled = Open.IsEnabled = Save.IsEnabled = !_saving && Artifacts.SelectedItem is ArtifactRow;
    private void Artifacts_OnSelectionChanged(object sender, SelectionChangedEventArgs e) { if (Preview is not null) Enable(); }
    private string Selected()
    {
        if (_displayed?.Id != _work.Snapshot?.Id) throw new InvalidOperationException("任务已变化，请重新选择成果。");
        return (Artifacts.SelectedItem as ArtifactRow)?.Id ?? throw new InvalidOperationException("请选择成果。");
    }
    private void Open_OnClick(object sender, RoutedEventArgs e)
    {
        try { var path = _work.ArtifactPath(Selected()); using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); Notice.Text = "已打开"; }
        catch (Exception error) { Notice.Text = error.Message; }
    }
    private void Preview_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var html = _work.Preview(Selected());
            var viewer = new System.Windows.Controls.WebBrowser();
            var window = new Window { Title = "Aurora · 内容预览", Width = 800, Height = 620, MaxHeight = SystemParameters.WorkArea.Height - 40, MaxWidth = SystemParameters.WorkArea.Width - 40, Owner = this, Content = viewer };
            viewer.Navigating += (_, args) => { if (args.Uri is not null && args.Uri.OriginalString != "about:blank") args.Cancel = true; };
            window.Loaded += (_, _) => viewer.NavigateToString(html);
            window.Closed += (_, _) => viewer.Dispose();
            window.Show();
        }
        catch (Exception error) { Notice.Text = error.Message; }
    }
    private async void Save_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var id = Selected(); var path = _work.ArtifactPath(id); var extension = System.IO.Path.GetExtension(path);
            var dialog = new SaveFileDialog { FileName = System.IO.Path.GetFileName(path), Filter = "Office 文件|*" + extension, DefaultExt = extension, AddExtension = true, OverwritePrompt = true };
            if (dialog.ShowDialog(this) != true) return;
            _saving = true; Enable(); await _export(id, dialog.FileName, _lifetime.Token);
            if (!_lifetime.IsCancellationRequested) Notice.Text = "另存操作已结束";
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { if (!_lifetime.IsCancellationRequested) Notice.Text = error.Message; }
        finally { _saving = false; if (!_lifetime.IsCancellationRequested) Enable(); }
    }
    private async void Pause_OnClick(object sender, RoutedEventArgs e) => await Command("暂停任务");
    private async void New_OnClick(object sender, RoutedEventArgs e) => await Command("新任务");
    private async void Resume_OnClick(object sender, RoutedEventArgs e) => await Command("继续任务");
    private async void Cancel_OnClick(object sender, RoutedEventArgs e) => await Command("取消任务");
    private async Task Command(string command) { try { await _command(command); if (!_closed) Refresh(); } catch (Exception error) { if (!_closed) Notice.Text = error.Message; } }
    private void Close_OnClick(object sender, RoutedEventArgs e) => Close();
}
