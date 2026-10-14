using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// This view only receives browser login results; passwords stay in the browser.
public partial class GatewayConnectionWindow : Window
{
    private GatewaySettings? _saved;
    private readonly Action<GatewaySettings?> _apply;
    private readonly Func<Uri, CancellationToken, Task<AccountLoginReply>> _login;
    private readonly Func<GatewaySettings, CancellationToken, Task> _logout;
    private readonly Func<GatewaySettings, CancellationToken, Task<TokenInfo>> _inspect;
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _loginAttempt;
    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(15) };
    private bool _closed, _saving, _configured, _keyMode;
    private bool _titleMarkAnimating, _titleMotionSubscribed;
    internal GatewayConnectionWindow(GatewaySettings? saved, Action<GatewaySettings?> apply, string error = "",
        Func<Uri, CancellationToken, Task<AccountLoginReply>>? login = null,
        Func<GatewaySettings, CancellationToken, Task>? logout = null, bool startLogin = false,
        Func<GatewaySettings, CancellationToken, Task<TokenInfo>>? inspectKey = null)
    {
        InitializeComponent(); Height = Math.Min(365, Math.Max(280, SystemParameters.WorkArea.Height - 32));
        _saved = saved; _apply = apply; _configured = saved is not null || error.Length > 0;
        _login = login ?? ((endpoint, cancellation) => BrowserAccountLogin.LoginAsync(_http, endpoint, cancellation));
        _logout = logout ?? ((settings, cancellation) => AccountProtocol.LogoutAsync(_http, settings.Endpoint, settings.Token, cancellation));
        _inspect = inspectKey ?? ((settings, cancellation) => new GatewayClient(_http, settings.Endpoint, settings.Token).InspectTokenAsync(cancellation));
        EndpointInput.Text = saved?.Endpoint.AbsoluteUri ?? "http://127.0.0.1:5284/";
        UpdateSavedState();
        if (saved?.Username is { } name) SetStatus(saved.SessionExpiresAt <= DateTimeOffset.UtcNow ? "登录已到期" : "已登录 " + name);
        else if (saved is not null) SetStatus("API key · 登录使用");
        if (error.Length > 0) SetStatus(error, true);
        Loaded += async (_, _) =>
        {
            if (!_titleMotionSubscribed)
            {
                SystemParameters.StaticPropertyChanged += TitleMotionSettingsChanged; _titleMotionSubscribed = true;
            }
            UpdateTitleMarkMotion();
            if (startLogin) { SelectMode(false); await SaveAsync(); } else LoginAccount.Focus();
        };
        IsVisibleChanged += (_, _) => UpdateTitleMarkMotion();
        PreviewKeyDown += (_, args) => { if (args.Key == System.Windows.Input.Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) =>
        {
            _closed = true; SystemParameters.StaticPropertyChanged -= TitleMotionSettingsChanged; _titleMotionSubscribed = false;
            StopTitleMarkMotion(); _closing.Cancel(); ApiKeyInput.Clear(); _saved = null; _http.Dispose(); _closing.Dispose();
        };
    }
    private void TitleMotionSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(SystemParameters.ClientAreaAnimation)) return;
        if (Dispatcher.CheckAccess()) UpdateTitleMarkMotion();
        else _ = Dispatcher.InvokeAsync(UpdateTitleMarkMotion);
    }
    private void UpdateTitleMarkMotion()
    {
        if (_closed) return;
        var animate = IsVisible && SystemParameters.ClientAreaAnimation;
        if (animate == _titleMarkAnimating) return;
        if (!animate) { StopTitleMarkMotion(); return; }
        _titleMarkAnimating = true;
        TitleMarkRotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(12)) { RepeatBehavior = RepeatBehavior.Forever });
    }
    private void StopTitleMarkMotion()
    {
        TitleMarkRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        TitleMarkRotation.Angle = 0; _titleMarkAnimating = false;
    }
    private void UpdateSavedState()
    {
        Disconnect.IsEnabled = !_saving && _configured;
        Disconnect.Content = _saved is not null && !AccountProtocol.IsSession(_saved.Token) ? "断开连接" : "退出登录";
    }
    internal void SelectMode(bool key)
    {
        if (_saving || _closed) return;
        _keyMode = key; ApiKeyInput.Clear(); ConnectionFields.Visibility = SaveConnection.Visibility = Visibility.Visible;
        Height = Math.Min(key ? 505 : 420, Math.Max(280, SystemParameters.WorkArea.Height - 32));
        ApiKeyPanel.Visibility = key ? Visibility.Visible : Visibility.Collapsed;
        SaveConnection.Content = key ? "登录使用" : "打开网页";
        LoginAccount.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(key ? "#34363B" : "#50535A"));
        UseApiKey.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(key ? "#50535A" : "#34363B"));
        if (key) ApiKeyInput.Focus();
    }
    private async void Account_OnClick(object sender, RoutedEventArgs e) { SelectMode(false); await SaveAsync(); }
    private void ApiKey_OnClick(object sender, RoutedEventArgs e) => SelectMode(true);
    private void SetStatus(string text, bool error = false)
    {
        ConnectionStatus.Text = text;
        ConnectionStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(error ? "#FFB4AF" : "#BEC2CB"));
    }
    private void SetBusy(bool busy)
    {
        _saving = busy; EndpointInput.IsEnabled = SaveConnection.IsEnabled = LoginAccount.IsEnabled = UseApiKey.IsEnabled = ApiKeyInput.IsEnabled = !busy;
        CloseButton.Content = busy && _loginAttempt is not null ? "取消" : "关闭"; UpdateSavedState();
    }
    private async void Save_OnClick(object sender, RoutedEventArgs e) => await SaveAsync();
    internal async Task SaveAsync()
    {
        if (_saving || _closed) return;
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _loginAttempt = attempt; var cancellation = attempt.Token;
        GatewaySettings? unapplied = null;
        try
        {
            var endpoint = GatewayValidation.Endpoint(EndpointInput.Text.Trim());
            SetBusy(true);
            TokenInfo quota;
            if (_keyMode)
            {
                var key = ApiKeyInput.Password.Trim(); ApiKeyInput.Clear();
                if (!ApiKeyProtocol.IsKey(key) && !AccountProtocol.IsLegacyToken(key)) throw new ArgumentException("API key格式无效。");
                unapplied = GatewaySettings.Create(endpoint.AbsoluteUri, key);
                SetStatus("正在验证 API key…"); quota = await _inspect(unapplied, cancellation);
            }
            else
            {
                SetStatus("等待网页登录…"); var result = await _login(endpoint, cancellation);
                AccountProtocol.ValidateReply(result); quota = result.Quota;
                unapplied = GatewaySettings.Create(endpoint.AbsoluteUri, result.AccessToken, result.Username, result.ExpiresAt);
            }
            var name = unapplied.Username;
            cancellation.ThrowIfCancellationRequested();
            _apply(unapplied); _saved = unapplied; unapplied = null; _configured = true;
            SetStatus((name is null ? "API key · 登录使用" : "已登录 " + name) + $" · {Math.Max(0, quota.TokenLimit - quota.UsedTokens - quota.ReservedTokens):N0} Token");
            Activate(); SaveConnection.Content = _keyMode ? "登录使用" : "重新登录";
        }
        catch (OperationCanceledException) { if (!_closed) SetStatus(attempt.IsCancellationRequested ? "已取消此次登录，原连接保留。" : "登录等待已结束，请重新打开网页。", true); }
        catch (HttpRequestException) { if (!_closed) SetStatus("无法连接服务器，请检查地址和网络；本机连接需先建立SSH隧道。", true); }
        catch (ArgumentException error) { if (!_closed) SetStatus(error.Message, true); }
        catch (InvalidOperationException error) { if (!_closed) SetStatus(error.Message, true); }
        catch (System.Net.Sockets.SocketException) { if (!_closed) SetStatus("无法接收本机登录结果，请关闭此窗口后重试。", true); }
        catch (System.ComponentModel.Win32Exception) { if (!_closed) SetStatus("无法打开默认浏览器，请设置默认浏览器后重试。", true); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { if (!_closed) SetStatus("登录或保存未完成，原连接保留。请检查服务器响应或本机写入权限。", true); }
        finally
        {
            ApiKeyInput.Clear();
            if (unapplied is not null && AccountProtocol.IsSession(unapplied.Token))
            {
                try
                {
                    using var cleanup = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
                    await AccountProtocol.LogoutAsync(cleanup, unapplied.Endpoint, unapplied.Token, CancellationToken.None);
                }
                catch (Exception failure) when (failure is HttpRequestException or OperationCanceledException or InvalidOperationException) { }
            }
            _loginAttempt = null; if (!_closed) SetBusy(false);
        }
    }
    private async void Disconnect_OnClick(object sender, RoutedEventArgs e) => await DisconnectAsync();
    internal async Task DisconnectAsync()
    {
        if (_saving || _closed || !_configured) return;
        var cancellation = _closing.Token;
        var serverLoggedOut = false;
        try
        {
            SetBusy(true); SetStatus("正在退出登录…");
            if (_saved is { } settings && AccountProtocol.IsSession(settings.Token)) { await _logout(settings, cancellation); serverLoggedOut = true; }
            cancellation.ThrowIfCancellationRequested(); _apply(null); _saved = null; _configured = false;
            SetStatus("已断开连接");
        }
        catch (OperationCanceledException) { if (!_closed) SetStatus("退出尚未完成，请检查连接后重试。", true); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException)
        { if (!_closed) SetStatus(serverLoggedOut ? "服务器已退出，但本机配置清理失败，请重试清理或重新登录。" : "无法完成退出，原连接配置保留。请稍后重试。", true); }
        finally { if (!_closed) SetBusy(false); }
    }
    private void Close_OnClick(object sender, RoutedEventArgs e)
    { if (_loginAttempt is not null) _loginAttempt.Cancel(); else Close(); }
    private void TitleBarClose_OnClick(object sender, RoutedEventArgs e) => Close();
}
