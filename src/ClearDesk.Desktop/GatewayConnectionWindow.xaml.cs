using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Only this view holds the transient password. It never enters planner/chat/configuration.
public partial class GatewayConnectionWindow : Window
{
    private GatewaySettings? _saved;
    private readonly Action<GatewaySettings?> _apply;
    private readonly Func<Uri, AccountLoginRequest, CancellationToken, Task<AccountLoginReply>> _login;
    private readonly Func<GatewaySettings, CancellationToken, Task> _logout;
    private readonly CancellationTokenSource _closing = new();
    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(15) };
    private bool _closed, _saving, _configured;
    internal GatewayConnectionWindow(GatewaySettings? saved, Action<GatewaySettings?> apply, string error = "",
        Func<Uri, AccountLoginRequest, CancellationToken, Task<AccountLoginReply>>? login = null,
        Func<GatewaySettings, CancellationToken, Task>? logout = null)
    {
        InitializeComponent(); Height = Math.Min(550, Math.Max(360, SystemParameters.WorkArea.Height - 32));
        _saved = saved; _apply = apply; _configured = saved is not null || error.Length > 0;
        _login = login ?? ((endpoint, input, cancellation) => AccountProtocol.LoginAsync(_http, endpoint, input, cancellation));
        _logout = logout ?? ((settings, cancellation) => AccountProtocol.LogoutAsync(_http, settings.Endpoint, settings.Token, cancellation));
        EndpointInput.Text = saved?.Endpoint.AbsoluteUri ?? "http://127.0.0.1:5284/"; UsernameInput.Text = saved?.Username ?? "";
        UpdateSavedState();
        if (saved?.Username is { } name) SetStatus(saved.SessionExpiresAt <= DateTimeOffset.UtcNow ? "登录状态已到期，请重新输入密码。" : "此设备已保存 " + name + " 的登录状态。重新输入密码可更换登录。");
        else if (saved is not null) SetStatus("已有旧连接。输入用户名和密码登录后，将更新为账号连接。");
        if (error.Length > 0) SetStatus(error, true);
        Loaded += (_, _) => { if (UsernameInput.Text.Length > 0) PasswordInput.Focus(); else UsernameInput.Focus(); };
        PreviewKeyDown += (_, args) => { if (args.Key == System.Windows.Input.Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => { _closed = true; _closing.Cancel(); PasswordInput.Clear(); _saved = null; _http.Dispose(); _closing.Dispose(); };
    }
    private void UpdateSavedState() => Disconnect.IsEnabled = !_saving && _configured;
    private void SetStatus(string text, bool error = false)
    {
        ConnectionStatus.Text = text;
        ConnectionStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(error ? "#FFB4AF" : "#BEC2CB"));
    }
    private void SetBusy(bool busy)
    {
        _saving = busy; EndpointInput.IsEnabled = UsernameInput.IsEnabled = PasswordInput.IsEnabled = SaveConnection.IsEnabled = !busy; UpdateSavedState();
    }
    private async void Save_OnClick(object sender, RoutedEventArgs e) => await SaveAsync();
    internal async Task SaveAsync()
    {
        if (_saving || _closed) return;
        var cancellation = _closing.Token;
        try
        {
            var endpoint = GatewayValidation.Endpoint(EndpointInput.Text.Trim());
            var input = new AccountLoginRequest(AccountProtocol.Username(UsernameInput.Text), PasswordInput.Password);
            AccountProtocol.Password(input.Password);
            SetBusy(true); SetStatus("正在登录…");
            var result = await _login(endpoint, input, cancellation);
            cancellation.ThrowIfCancellationRequested();
            var settings = GatewaySettings.Create(endpoint.AbsoluteUri, result.AccessToken, result.Username, result.ExpiresAt);
            if (settings.Username != input.Username) throw new InvalidDataException("登录账号与请求不匹配。");
            _apply(settings); _saved = settings; _configured = true; PasswordInput.Clear(); UsernameInput.Text = result.Username;
            SetStatus("已登录 " + result.Username + $"。剩余额度 {Math.Max(0, result.Quota.TokenLimit - result.Quota.UsedTokens - result.Quota.ReservedTokens):N0} Token。");
        }
        catch (OperationCanceledException) { if (!_closed) SetStatus("登录超时，请检查连接后重试。", true); }
        catch (HttpRequestException) { if (!_closed) SetStatus("无法连接服务器，请检查地址和网络；本机连接需先建立SSH隧道。", true); }
        catch (ArgumentException error) { if (!_closed) SetStatus(error.Message, true); }
        catch (InvalidOperationException error) { if (!_closed) SetStatus(error.Message, true); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { if (!_closed) SetStatus("登录或保存未完成，原连接保留。请检查服务器响应或本机写入权限。", true); }
        finally { if (!_closed) { PasswordInput.Clear(); SetBusy(false); } }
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
            if (_saved is { } settings) { await _logout(settings, cancellation); serverLoggedOut = AccountProtocol.IsSession(settings.Token); }
            cancellation.ThrowIfCancellationRequested(); _apply(null); _saved = null; _configured = false; PasswordInput.Clear();
            SetStatus("已退出登录。组件和聊天记录保留。");
        }
        catch (OperationCanceledException) { if (!_closed) SetStatus("退出尚未完成，请检查连接后重试。", true); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException)
        { if (!_closed) SetStatus(serverLoggedOut ? "服务器已退出，但本机配置清理失败，请重试清理或重新登录。" : "无法完成退出，原连接配置保留。请稍后重试。", true); }
        finally { if (!_closed) { PasswordInput.Clear(); SetBusy(false); } }
    }
    private void Close_OnClick(object sender, RoutedEventArgs e) => Close();
}
