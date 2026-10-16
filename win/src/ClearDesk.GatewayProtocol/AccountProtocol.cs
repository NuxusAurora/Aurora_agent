using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClearDesk.Core;

namespace ClearDesk.GatewayProtocol;

public sealed record AccountLoginRequest(string Username, string Password) { public override string ToString() => "Aurora账号登录（密码已隐藏）"; }
public sealed record AccountLoginReply(string AccessToken, string Username, DateTimeOffset ExpiresAt, TokenInfo Quota) { public override string ToString() => "Aurora登录结果（凭据已隐藏）"; }
public sealed record CreateAccountRequest(string Username, string Password, string? TokenId = null, bool Administrator = false) { public override string ToString() => "Aurora账号创建（密码已隐藏）"; }
public sealed record AccountUpdate(string? Password = null, bool? Enabled = null, bool? Administrator = null, string? TokenId = null) { public override string ToString() => "Aurora账号更新（密码已隐藏）"; }
public sealed record AccountInfo(string Id, string Username, string? TokenId, bool Enabled, DateTimeOffset CreatedAt, bool Administrator = false);

public static partial class AccountProtocol
{
    public const string SessionPrefix = "aurora_session_";
    // Space nicknames are display text, not legacy normalized account identifiers.
    public static string DisplayName(string value)
    {
        if (value is not { Length: >= 1 and <= 40 } || value.Any(char.IsControl))
            throw new ArgumentException("账号昵称需为1至40个字符，且不能包含控制字符。");
        return value;
    }
    public static string Username(string value)
    {
        value = value?.Trim() ?? "";
        if (!UsernamePattern().IsMatch(value)) throw new ArgumentException("用户名需为3至32位英文字母、数字、点、下划线或连字符。");
        return value.ToLowerInvariant();
    }
    public static void Password(string value)
    {
        if (value is not { Length: >= 10 and <= 128 } || value.Contains('\0')) throw new ArgumentException("密码需为10至128个字符。");
    }
    public static bool IsSession(string value) => value is not null && value.StartsWith(SessionPrefix, StringComparison.Ordinal) &&
        value.Length == SessionPrefix.Length + 43 && value[SessionPrefix.Length..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    public static bool IsLegacyToken(string value) => value is not null && value.Length == 50 && value.StartsWith("aurora_", StringComparison.Ordinal) &&
        value[7..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    public static async Task<AccountLoginReply> LoginAsync(HttpClient http, Uri endpoint, AccountLoginRequest input, CancellationToken cancellation)
    {
        var name = Username(input.Username); Password(input.Password);
        endpoint = GatewayValidation.Endpoint(endpoint.AbsoluteUri);
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "v1/login"))
        { Content = JsonContent.Create(new AccountLoginRequest(name, input.Password), options: JsonData.Options) };
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "用户名或密码不正确，或账号已停用。",
            HttpStatusCode.TooManyRequests => "登录尝试过多，请稍后重试。",
            HttpStatusCode.NotFound => "服务器尚未支持账号登录，请更新Aurora网关。",
            _ => "服务器暂时无法登录，请检查连接后重试。"
        });
        var bytes = await GatewayValidation.ReadBoundedAsync(response.Content, 8192, cancellation);
        var result = JsonSerializer.Deserialize<AccountLoginReply>(bytes, JsonData.Options);
        ValidateReply(result);
        if (result.Username != name) throw new InvalidDataException("登录账号与请求不匹配。");
        cancellation.ThrowIfCancellationRequested(); return result;
    }
    public static void ValidateReply([System.Diagnostics.CodeAnalysis.NotNull] AccountLoginReply? result)
    {
        if (result is null || !IsSession(result.AccessToken) || result.Username != DisplayName(result.Username) || result.ExpiresAt <= DateTimeOffset.UtcNow ||
            result.ExpiresAt > DateTimeOffset.UtcNow.AddDays(31) || result.Quota is null || result.Quota.Revoked || result.Quota.TokenLimit < 0 ||
            result.Quota.UsedTokens < 0 || result.Quota.ReservedTokens < 0 || result.Quota.ExpiresAt < result.ExpiresAt ||
            result.Quota.Variants is not { Length: > 0 and <= 2 } || result.Quota.Variants.Any(v => v is not ("light" or "pro")))
            throw new InvalidDataException("服务器未返回有效的登录结果。");
    }
    public static async Task LogoutAsync(HttpClient http, Uri endpoint, string credential, CancellationToken cancellation)
    {
        if (!IsSession(credential)) return;
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "v1/logout"));
        message.Headers.Authorization = new("Bearer", credential);
        using var response = await http.SendAsync(message, cancellation);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("服务器无法完成退出，原登录保留；请稍后重试。");
    }
    [GeneratedRegex(@"^[A-Za-z0-9_.-]{3,32}$", RegexOptions.CultureInvariant)] private static partial Regex UsernamePattern();
}
