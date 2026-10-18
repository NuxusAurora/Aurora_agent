using System.IO;
using System.Net.Http;
using System.Windows;

namespace ClearDesk.Desktop;

public partial class UpdateWindow : Window
{
    private readonly HttpClient? _ownedHttp;
    private readonly ClientUpdates _updates;
    private readonly Func<PreparedClientUpdate, CancellationToken, Task> _install;
    private CancellationTokenSource? _operation;
    private ClientRelease? _release;
    private bool _closed;
    private bool _quickInstall;
    internal event Action<ClientRelease?>? ReleaseChecked;
    internal bool OperationClean => _operation is null;
    internal UpdateWindow(Action<PreparedClientUpdate> install, ClientUpdates? updates = null)
        : this((update, _) => { install(update); return Task.CompletedTask; }, updates) { }
    internal UpdateWindow(Func<PreparedClientUpdate, CancellationToken, Task> install, ClientUpdates? updates = null, Uri? server = null)
    {
        InitializeComponent(); _install = install;
        if (updates is null)
        {
            _ownedHttp = new(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
            _updates = new(_ownedHttp, server);
        }
        else _updates = updates;
        var version = ClientUpdates.CurrentVersion;
        VersionText.Text = $"当前版本 {version.Major}.{version.Minor}.{version.Build}";
        Loaded += async (_, _) => { if (_quickInstall) await InstallAsync(); else await CheckAsync(); };
        Closed += (_, _) => { _closed = true; _operation?.Cancel(); _ownedHttp?.Dispose(); };
    }
    private void Dismiss_OnClick(object sender, RoutedEventArgs e) => Close();
    private async void Check_OnClick(object sender, RoutedEventArgs e) => await CheckAsync();
    private async void Install_OnClick(object sender, RoutedEventArgs e) => await InstallAsync();
    internal void PrepareQuickInstall(ClientRelease release)
    {
        if (IsLoaded || _closed) throw new InvalidOperationException("更新窗口已打开");
        _release = release; _quickInstall = true;
        CheckUpdate.Visibility = Visibility.Collapsed;
        InstallUpdate.Visibility = Visibility.Visible;
    }
    internal async Task CheckAsync()
    {
        if (_closed || _operation is not null) return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20)); _operation = deadline;
        CheckUpdate.IsEnabled = false; InstallUpdate.Visibility = Visibility.Collapsed;
        UpdateStatus.Text = "正在检查更新…"; _release = null;
        try
        {
            var release = await _updates.CheckAsync(deadline.Token);
            if (_closed || deadline.IsCancellationRequested) return;
            _release = release;
            ReleaseChecked?.Invoke(release);
            UpdateStatus.Text = release is null ? "已是最新版本" : $"发现新版本 {release.Version}";
            InstallUpdate.Visibility = release is null ? Visibility.Collapsed : Visibility.Visible;
            CheckUpdate.Visibility = release is null ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception error) { if (!_closed) UpdateStatus.Text = FriendlyError(error, false); }
        finally { _operation = null; if (!_closed) CheckUpdate.IsEnabled = true; }
    }
    internal async Task InstallAsync()
    {
        if (_closed || _operation is not null || _release is null) return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(15)); _operation = deadline;
        InstallUpdate.IsEnabled = false; UpdateStatus.Text = "正在下载更新…";
        DownloadProgress.Visibility = Visibility.Visible; DownloadProgress.Value = 0; DismissUpdate.Content = "取消";
        try
        {
            using var update = await _updates.DownloadAsync(_release, new Progress<double>(value => { if (!_closed) DownloadProgress.Value = value; }), deadline.Token);
            if (_closed || deadline.IsCancellationRequested) return;
            UpdateStatus.Text = "正在准备安装…";
            await _install(update, deadline.Token); // Transfer only after helper readiness.
            if (_closed || deadline.IsCancellationRequested) return;
            Close();
        }
        catch (Exception error) { if (!_closed) UpdateStatus.Text = FriendlyError(error, true); }
        finally
        {
            _operation = null;
            if (!_closed) { InstallUpdate.IsEnabled = true; DownloadProgress.Visibility = Visibility.Collapsed; DismissUpdate.Content = "关闭"; }
        }
    }
    private static string FriendlyError(Exception error, bool download) => error switch
    {
        OperationCanceledException => download ? "下载超时，请重试" : "检查超时，请重试",
        HttpRequestException => "无法连接更新服务，请重试",
        InvalidDataException or InvalidOperationException => error.Message,
        _ => download ? "无法安装更新，请重试" : "无法读取发布版本，请重试"
    };
}
