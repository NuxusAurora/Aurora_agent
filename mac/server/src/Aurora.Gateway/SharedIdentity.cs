using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public interface IPlanQuota
{
    Task<TokenInfo> InspectAsync(LedgerAccess access, CancellationToken cancellation);
    Task<Reservation> ReserveAsync(LedgerAccess access, string variant, long maximum, CancellationToken cancellation);
    Task SettleAsync(Reservation reservation, long? usage, UsageDetails details);
}
public sealed class LocalPlanQuota(TokenLedger ledger) : IPlanQuota
{
    public Task<TokenInfo> InspectAsync(LedgerAccess access, CancellationToken cancellation) => Task.FromResult(ledger.Inspect(access));
    public Task<Reservation> ReserveAsync(LedgerAccess access, string variant, long maximum, CancellationToken cancellation) => Task.FromResult(ledger.ReserveRequest(access, variant, maximum));
    public Task SettleAsync(Reservation reservation, long? usage, UsageDetails details) { ledger.Settle(reservation, usage, details); return Task.CompletedTask; }
}
public sealed class SharedIdentity : IPlanQuota, IDisposable
{
    private sealed record Identity(TokenInfo Quota, string CredentialKind, string? ApiKeyId, string? ApiKeyName);
    private sealed record Settlement(string OperationId, string Status, long ChargedTokens);
    private readonly Uri _authority;
    private readonly string _key;
    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = Timeout.InfiniteTimeSpan };
    public SharedIdentity(string endpoint, string key)
    {
        _authority = GatewayValidation.Endpoint(endpoint);
        if (!_authority.IsLoopback || key.Length < 43 || _authority.AbsolutePath != "/") throw new ArgumentException("共享身份服务必须是固定回环入口，并配置独立维护凭据。");
        _key = key;
    }
    private async Task<T> Command<T>(string route, string? credential, object body, CancellationToken cancellation)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(_authority, route)) { Content = JsonContent.Create(body, options: JsonData.Options) };
            message.Headers.Add("X-Aurora-Federation", _key);
            if (credential is not null) message.Headers.Authorization = new("Bearer", credential);
            try
            {
                using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!response.IsSuccessStatusCode)
                {
                    if ((int)response.StatusCode >= 500 && attempt < 2) { await Task.Delay(100, cancellation); continue; }
                    throw new GatewayFailure((int)response.StatusCode, "shared_identity", response.StatusCode switch
                    { HttpStatusCode.Unauthorized => "共享账号或令牌无效。", HttpStatusCode.PaymentRequired => "共享额度已用尽。", HttpStatusCode.TooManyRequests => "该账号已有请求或请求过于频繁。", _ => "共享身份或额度操作未完成。" });
                }
                var bytes = await GatewayValidation.ReadBoundedAsync(response.Content, 16384, timeout.Token);
                return JsonSerializer.Deserialize<T>(bytes, JsonData.Options) ?? throw new InvalidDataException("共享身份响应为空。");
            }
            catch (Exception error) when ((error is HttpRequestException || error is OperationCanceledException && !cancellation.IsCancellationRequested) && attempt < 2)
            { await Task.Delay(100, cancellation); }
        }
    }
    public async Task<LedgerAccess> ResolveAsync(string credential, CancellationToken cancellation)
    {
        var identity = await Command<Identity>("internal/mac/resolve", credential, new { }, cancellation);
        return new(identity.Quota.Id, identity.CredentialKind, identity.ApiKeyId, identity.ApiKeyName, credential);
    }
    public async Task<TokenInfo> InspectAsync(LedgerAccess access, CancellationToken cancellation)
        => (await Command<Identity>("internal/mac/resolve", access.ExternalCredential, new { }, cancellation)).Quota;
    public async Task<Reservation> ReserveAsync(LedgerAccess access, string variant, long maximum, CancellationToken cancellation)
    {
        var id = Guid.NewGuid().ToString("N");
        try { return await Command<Reservation>("internal/mac/reserve", access.ExternalCredential, new { operation_id = id, variant, maximum }, cancellation); }
        catch
        {
            try { await SettleAsync(new(access.Id, id, 1), 0, new(variant, "unknown", "cancelled_before_provider", 0, 0)); } catch { }
            throw;
        }
    }
    public async Task SettleAsync(Reservation reservation, long? usage, UsageDetails details)
    {
        var result = await Command<Settlement>("internal/mac/settle", null, new { operation_id = reservation.Id, usage, details }, CancellationToken.None);
        if (result.Status != "settled") throw new GatewayFailure(503, "shared_settlement_interrupted", "共享请求已按中断预留结算，未返回可执行计划。");
    }
    private async Task<HttpResponseMessage> Forward(HttpContext context, string path, HttpMethod? method = null)
    {
        var message = new HttpRequestMessage(method ?? new HttpMethod(context.Request.Method), new Uri(_authority, path));
        if (method is null && context.Request.ContentLength is > 0 || method is null && context.Request.Headers.ContainsKey("Transfer-Encoding"))
            message.Content = new StreamContent(context.Request.Body);
        foreach (var name in new[] { "Authorization", "Cookie", "Origin", "X-CSRF-Token", "X-Aurora-CSRF", "Sec-Fetch-Site", "Accept" })
            if (context.Request.Headers.TryGetValue(name, out var value)) message.Headers.TryAddWithoutValidation(name, value.ToArray());
        if (message.Content is not null && context.Request.ContentType is { } type) message.Content.Headers.TryAddWithoutValidation("Content-Type", type);
        message.Headers.Host = context.Request.Host.Value;
        message.Headers.TryAddWithoutValidation("X-Forwarded-For", context.Connection.RemoteIpAddress?.ToString());
        message.Headers.TryAddWithoutValidation("X-Forwarded-Proto", context.Request.Scheme);
        try { return await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted); }
        finally { message.Dispose(); }
    }
    private static bool SameKey(string a, string b) => a.Length >= 43 && CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(a)), SHA256.HashData(Encoding.UTF8.GetBytes(b)));
    public async Task Proxy(HttpContext context, RequestDelegate next, ProviderSettings provider, string maintenanceKey)
    {
        var path = context.Request.Path.Value ?? "";
        var known = context.Request.Path.StartsWithSegments("/admin") || context.Request.Path.StartsWithSegments("/auth") ||
            context.Request.Path.StartsWithSegments("/client") || context.Request.Path.StartsWithSegments("/v1/browser-login") ||
            path is "/v1/login" or "/v1/logout" or "/v1/token" or "/v1/token-reminder" or "/v1/recovery/verify-password";
        if (!known) { await next(context); return; }
        if (path.Split('/').Any(segment => Uri.UnescapeDataString(segment) is "." or "..")) throw new ArgumentException("代理路径无效。");
        if (!context.Request.IsHttps && (context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote)))
            throw new GatewayFailure(403, "shared_transport", "共享账号需要HTTPS或SSH隧道。");
        var limit = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (limit is not null) limit.MaxRequestBodySize = path.StartsWith("/admin/provider", StringComparison.Ordinal) ? ProviderSettings.MaximumBytes : 4096;
        if (path.StartsWith("/admin/provider", StringComparison.Ordinal))
        {
            if (!SameKey(AdminAccess.Bearer(context), maintenanceKey))
            {
                using var authentication = await Forward(context, "admin/session", HttpMethod.Get);
                if (!authentication.IsSuccessStatusCode) throw new GatewayFailure(401, "admin_unauthorized", "请使用共享管理员账号登录。");
                using var info = JsonDocument.Parse(await GatewayValidation.ReadBoundedAsync(authentication.Content, 4096, context.RequestAborted));
                if (!info.RootElement.TryGetProperty("username", out var username) || username.ValueKind != JsonValueKind.String)
                    throw new GatewayFailure(401, "admin_unauthorized", "需要已设置的共享管理员账号。");
                if (context.Request.Method != "GET" && (!info.RootElement.TryGetProperty("csrf", out var csrf) ||
                    !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(csrf.GetString() ?? ""), Encoding.UTF8.GetBytes(context.Request.Headers["X-Aurora-CSRF"].ToString())) ||
                    context.Request.Headers.Origin != $"{context.Request.Scheme}://{context.Request.Host}"))
                    throw new GatewayFailure(403, "csrf", "页面已过期或来源无效。");
            }
            if (path == "/admin/provider" && context.Request.Method == "GET") { await context.Response.WriteAsJsonAsync(provider.Status(), JsonData.Options); return; }
            if (path == "/admin/provider" && context.Request.Method == "PUT")
            {
                var update = await context.Request.ReadFromJsonAsync<ProviderUpdate>(JsonData.Options, context.RequestAborted) ?? throw new ArgumentException("配置为空。");
                provider.Update(update); await context.Response.WriteAsJsonAsync(provider.Status(), JsonData.Options); return;
            }
            if (path == "/admin/provider/models" && context.Request.Method == "POST")
            {
                var update = await context.Request.ReadFromJsonAsync<ProviderConnectionUpdate>(JsonData.Options, context.RequestAborted) ?? throw new ArgumentException("配置为空。");
                using var models = new ProviderModels(_http);
                await context.Response.WriteAsJsonAsync(await models.ListAsync(provider.Candidate(update), context.RequestAborted), JsonData.Options); return;
            }
            context.Response.StatusCode = 404; return;
        }
        using var response = await Forward(context, path.TrimStart('/') + context.Request.QueryString);
        context.Response.StatusCode = (int)response.StatusCode;
        foreach (var header in response.Headers.Concat(response.Content.Headers))
            if (!new[] { "Transfer-Encoding", "Connection", "Content-Length" }.Contains(header.Key, StringComparer.OrdinalIgnoreCase)) context.Response.Headers[header.Key] = header.Value.ToArray();
        if (path == "/admin/overview" && response.IsSuccessStatusCode)
        {
            using var overview = JsonDocument.Parse(await GatewayValidation.ReadBoundedAsync(response.Content, 4_194_304, context.RequestAborted));
            var snapshot = overview.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value.Clone());
            snapshot["provider"] = provider.Status();
            await context.Response.WriteAsJsonAsync(snapshot, JsonData.Options); return;
        }
        await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
    public void Dispose() => _http.Dispose();
}
