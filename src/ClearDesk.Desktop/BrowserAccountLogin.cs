using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Owns one temporary IPv4 loopback listener. No protocol registration or elevated URL ACL.
internal static class BrowserAccountLogin
{
    internal static async Task<AccountLoginReply> LoginAsync(HttpClient http, Uri endpoint, CancellationToken cancellation, Action<Uri>? openBrowser = null)
    {
        endpoint = GatewayValidation.Endpoint(endpoint.AbsoluteUri);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        lifetime.CancelAfter(TimeSpan.FromMinutes(5));
        var token = lifetime.Token; var state = BrowserLoginProtocol.Secret(); var verifier = BrowserLoginProtocol.Secret();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        try
        {
            listener.Start(8);
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var callback = new Uri($"http://127.0.0.1:{port}" + BrowserLoginProtocol.CallbackPath);
            var started = await BrowserLoginProtocol.StartAsync(http, endpoint, new(callback.AbsoluteUri, state, BrowserLoginProtocol.Challenge(verifier)), token);
            token.ThrowIfCancellationRequested();
            (openBrowser ?? (uri => { using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }))(BrowserLoginProtocol.AuthorizationUri(endpoint, started.RequestId));
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync(token);
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(token); requestTimeout.CancelAfter(TimeSpan.FromSeconds(3));
                var stream = client.GetStream();
                string? code;
                try { code = await ReadCallbackAsync(stream, callback, state, requestTimeout.Token); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { continue; }
                catch (IOException) { continue; }
                if (code is null) { await RespondAsync(stream, false, token); continue; }
                try
                {
                    var result = await BrowserLoginProtocol.ExchangeAsync(http, endpoint, new(started.RequestId, code, verifier), token);
                    // Browser success means exchange finished; persistence is reported by the desktop view.
                    try { await RespondAsync(stream, true, token, new Uri(endpoint, "client/")); } catch (Exception error) when (error is IOException or OperationCanceledException) { }
                    return result;
                }
                catch { try { await RespondAsync(stream, false, token); } catch (Exception error) when (error is IOException or OperationCanceledException) { } throw; }
            }
        }
        finally { listener.Stop(); }
    }
    private static async Task<string?> ReadCallbackAsync(NetworkStream stream, Uri callback, string state, CancellationToken cancellation)
    {
        var data = new byte[8192]; var length = 0;
        while (length < data.Length)
        {
            var count = await stream.ReadAsync(data.AsMemory(length), cancellation); if (count == 0) return null;
            length += count; var request = Encoding.ASCII.GetString(data, 0, length);
            if (!request.Contains("\r\n\r\n", StringComparison.Ordinal)) continue;
            var lines = request.Split("\r\n"); var first = lines[0].Split(' ');
            if (first.Length != 3 || first[0] != "GET" || first[2] != "HTTP/1.1" || !first[1].StartsWith(BrowserLoginProtocol.CallbackPath + "?", StringComparison.Ordinal) ||
                lines.Count(line => line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) != 1 ||
                !lines.Any(line => line.Equals("Host: " + callback.Authority, StringComparison.OrdinalIgnoreCase))) return null;
            if (!Uri.TryCreate(callback, first[1], out var uri) || uri.AbsolutePath != callback.AbsolutePath || uri.Host != callback.Host || uri.Port != callback.Port) return null;
            var fields = uri.Query[1..].Split('&').Select(part => part.Split('=', 2)).ToArray();
            if (fields.Length != 2 || fields.Any(field => field.Length != 2) || fields.Count(field => field[0] == "state") != 1 || fields.Count(field => field[0] == "code") != 1) return null;
            var returnedState = fields.Single(field => field[0] == "state")[1]; var code = fields.Single(field => field[0] == "code")[1];
            return returnedState == state && BrowserLoginProtocol.ValidSecret(code) ? code : null;
        }
        return null;
    }
    private static async Task RespondAsync(NetworkStream stream, bool success, CancellationToken cancellation, Uri? accountPage = null)
    {
        var portal = accountPage is null ? "" : WebUtility.HtmlEncode(accountPage.AbsoluteUri);
        var body = Encoding.UTF8.GetBytes("<!doctype html><html lang=\"zh-CN\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" + (accountPage is null ? "" : "<meta http-equiv=\"refresh\" content=\"0;url=" + portal + "\">") + "<title>Aurora</title><style>body{margin:0;background:#f5f5f7;color:#22252a;font:16px/1.5 system-ui,Segoe UI,Microsoft YaHei UI,sans-serif}main{max-width:360px;margin:10vh auto;padding:32px 24px}h1{font-size:26px;font-weight:650}p{color:#555b65}</style><body><main><h1>" +
            (success ? "认证完成" : "此次返回未通过验证") + "</h1><p>" + (success ? "请返回 Aurora 查看登录结果，可以关闭此网页。" : "请返回 Aurora 重新打开登录网页。") + "</p></main></body></html>");
        var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {(success ? "200 OK" : "400 Bad Request")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header, cancellation); await stream.WriteAsync(body, cancellation);
    }
}
