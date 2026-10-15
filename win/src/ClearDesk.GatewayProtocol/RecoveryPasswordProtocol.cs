using System.Net;
using System.Net.Http.Json;
using ClearDesk.Core;

namespace ClearDesk.GatewayProtocol;

public sealed record RecoveryPasswordRequest(string Password) { public override string ToString() => "恢复账号验证（密码已隐藏）"; }
public static class RecoveryPasswordProtocol
{
    public static async Task VerifyAsync(HttpClient http, Uri endpoint, string session, string password, CancellationToken cancellation)
    {
        if (!AccountProtocol.IsSession(session)) throw new InvalidOperationException("请先使用Aurora空间账号登录，旧令牌不能验证恢复密码。");
        if (password.Length is < 8 or > 128) throw new ArgumentException("密码需为8至128个字符。");
        endpoint = GatewayValidation.Endpoint(endpoint.AbsoluteUri);
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "v1/recovery/verify-password"))
        { Content = JsonContent.Create(new RecoveryPasswordRequest(password), options: JsonData.Options) };
        message.Headers.Authorization = new("Bearer", session);
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (response.StatusCode != HttpStatusCode.NoContent) throw new InvalidOperationException(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "空间账号密码不正确，或当前登录已失效。",
            HttpStatusCode.TooManyRequests => "密码尝试过多，请稍后重试。",
            HttpStatusCode.NotFound => "服务器尚未支持恢复密码验证，请更新Windows网关。",
            _ => "服务器无法验证空间账号密码，未执行恢复。"
        });
        cancellation.ThrowIfCancellationRequested();
    }
}
