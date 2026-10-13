using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Owns only the editable view and its cancellable, non-billable token check.
public partial class GatewayConnectionWindow : Window
{
    private GatewaySettings? _saved;
    private readonly Action<GatewaySettings?> _apply;
    private readonly Func<GatewaySettings, CancellationToken, Task<TokenInfo>> _verify;
    private readonly CancellationTokenSource _closing = new();
    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(15) };
    private bool _closed;
    private bool _saving;
    private bool _configured;

    internal GatewayConnectionWindow(GatewaySettings? saved, Action<GatewaySettings?> apply, string error = "",
        Func<GatewaySettings, CancellationToken, Task<TokenInfo>>? verify = null)
    {
        InitializeComponent(); _saved = saved; _apply = apply; _configured = saved is not null || error.Length > 0;
        _verify = verify ?? ((settings, cancellation) => new GatewayClient(_http, settings.Endpoint, settings.Token).InspectTokenAsync(cancellation));
        EndpointInput.Text = saved?.Endpoint.AbsoluteUri ?? "http://127.0.0.1:5284/";
        UpdateSavedState();
        if (error.Length > 0) SetStatus(error, true);
        Loaded += (_, _) => { if (saved is null) TokenInput.Focus(); else EndpointInput.Focus(); };
        PreviewKeyDown += (_, args) => { if (args.Key == System.Windows.Input.Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) =>
        {
            _closed = true; _closing.Cancel(); TokenInput.Clear(); _saved = null;
            _http.Dispose(); _closing.Dispose();
        };
    }
    private void UpdateSavedState()
    {
        Disconnect.IsEnabled = !_saving && _configured;
        TokenHint.Text = _saved is null ? "填写 aurora_ 开头的访问令牌。" : "已保存令牌；留空保留，输入新令牌可替换。";
    }
    private void SetStatus(string text, bool error = false)
    {
        ConnectionStatus.Text = text;
        ConnectionStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(error ? "#FFB4AF" : "#BEC2CB"));
    }
    private async void Save_OnClick(object sender, RoutedEventArgs e) => await SaveAsync();
    internal async Task SaveAsync()
    {
        if (_saving || _closed) return;
        var cancellation = _closing.Token;
        try
        {
            var settings = GatewaySettings.Create(EndpointInput.Text, TokenInput.Password.Length > 0 ? TokenInput.Password : _saved?.Token ?? "");
            _saving = true; EndpointInput.IsEnabled = TokenInput.IsEnabled = SaveConnection.IsEnabled = false;
            UpdateSavedState(); SetStatus("正在验证令牌…");
            var info = await _verify(settings, cancellation);
            cancellation.ThrowIfCancellationRequested();
            _apply(settings);
            _saved = settings; _configured = true; TokenInput.Clear(); EndpointInput.Text = settings.Endpoint.AbsoluteUri;
            var remaining = Math.Max(0, info.TokenLimit - info.UsedTokens - info.ReservedTokens);
            SetStatus($"令牌有效，已保存。剩余额度 {remaining:N0} Token；下次请求生效。");
        }
        catch (OperationCanceledException) { if (!_closed) SetStatus("验证超时，请检查服务器地址和网络后重试。", true); }
        catch (HttpRequestException) { if (!_closed) SetStatus("无法连接服务器，请检查地址和网络。本机连接需先建立 SSH 隧道。", true); }
        catch (ArgumentException error) { if (!_closed) SetStatus(error.Message, true); }
        catch (InvalidOperationException error) { if (!_closed) SetStatus(error.Message, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { if (!_closed) SetStatus("验证或保存未完成，原连接保留。请检查服务器响应或本机写入权限。", true); }
        finally
        {
            _saving = false;
            if (!_closed) { EndpointInput.IsEnabled = TokenInput.IsEnabled = SaveConnection.IsEnabled = true; UpdateSavedState(); }
        }
    }
    private void Disconnect_OnClick(object sender, RoutedEventArgs e) => DisconnectNow();
    internal void DisconnectNow()
    {
        if (_saving || _closed || !_configured) return;
        try { _apply(null); _saved = null; _configured = false; TokenInput.Clear(); UpdateSavedState(); SetStatus("已断开连接。重新配置令牌后可继续使用AI；组件和聊天记录保留。"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        { SetStatus("无法断开连接，原设置保留。请稍后重试。", true); }
    }
    private void Close_OnClick(object sender, RoutedEventArgs e) => Close();
}
