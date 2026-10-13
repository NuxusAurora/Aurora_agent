using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;

namespace ClearDesk.GatewayProtocol;

public sealed record BrowserLoginStart(string RedirectUri, string State, string CodeChallenge);
public sealed record BrowserLoginStarted(string RequestId, DateTimeOffset ExpiresAt);
public sealed record BrowserLoginAuthorize(string RequestId, string Csrf, string Username, string Password)
{ public override string ToString() => "Aurora网页认证（密码已隐藏）"; }
public sealed record BrowserLoginExchange(string RequestId, string Code, string CodeVerifier)
{ public override string ToString() => "Aurora授权码兑换（校验值已隐藏）"; }

public static class BrowserLoginProtocol
{
    public const string CallbackPath = "/aurora/callback/";
    public static string Secret() => Encode(RandomNumberGenerator.GetBytes(32));
    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static string Challenge(string verifier) => Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    public static bool ValidSecret(string? value) => value is { Length: 43 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    public static Uri Callback(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "http" || uri.Host != "127.0.0.1" ||
            uri.Port is < 1024 or > 65535 || uri.UserInfo.Length > 0 || uri.AbsolutePath != CallbackPath || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            throw new ArgumentException("登录回调必须是本机临时端口。");
        return uri;
    }
    public static Uri AuthorizationUri(Uri endpoint, string id)
    {
        if (!ValidSecret(id)) throw new InvalidDataException("服务器未返回有效的授权请求。");
        return new(GatewayValidation.Endpoint(endpoint.AbsoluteUri), "auth/desktop?request=" + id);
    }
    public static Uri ClientPageUri(Uri endpoint, string? id = null)
    {
        if (id is not null && !ValidSecret(id)) throw new InvalidDataException("服务器未返回有效的授权请求。");
        return new(GatewayValidation.Endpoint(endpoint.AbsoluteUri), "client/" + (id is null ? "" : "?request=" + id));
    }
    private static async Task<T> Post<T>(HttpClient http, Uri endpoint, string path, object input, CancellationToken cancellation)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(GatewayValidation.Endpoint(endpoint.AbsoluteUri), path))
        { Content = JsonContent.Create(input, input.GetType(), options: JsonData.Options) };
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException((int)response.StatusCode switch
        {
            404 => "服务器尚未支持浏览器登录，请更新Aurora网关。",
            429 => "登录尝试过多，请稍后重试。",
            400 or 401 or 410 => "此次浏览器登录已失效，请重新打开网页。",
            _ => "服务器暂时无法登录，请检查连接后重试。"
        });
        var bytes = await GatewayValidation.ReadBoundedAsync(response.Content, 8192, cancellation);
        return JsonSerializer.Deserialize<T>(bytes, JsonData.Options) ?? throw new InvalidDataException("服务器未返回登录结果。");
    }
    public static async Task<BrowserLoginStarted> StartAsync(HttpClient http, Uri endpoint, BrowserLoginStart input, CancellationToken cancellation)
    {
        _ = Callback(input.RedirectUri);
        if (!ValidSecret(input.State) || !ValidSecret(input.CodeChallenge)) throw new ArgumentException("登录校验参数无效。");
        var result = await Post<BrowserLoginStarted>(http, endpoint, "v1/browser-login/start", input, cancellation);
        if (!ValidSecret(result.RequestId) || result.ExpiresAt <= DateTimeOffset.UtcNow || result.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(6))
            throw new InvalidDataException("服务器未返回有效的授权请求。");
        return result;
    }
    public static async Task<AccountLoginReply> ExchangeAsync(HttpClient http, Uri endpoint, BrowserLoginExchange input, CancellationToken cancellation)
    {
        var result = await Post<AccountLoginReply>(http, endpoint, "v1/browser-login/exchange", input, cancellation);
        AccountProtocol.ValidateReply(result);
        return result;
    }
}
