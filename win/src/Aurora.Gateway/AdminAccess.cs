using System.Net;
using System.Security.Cryptography;
using System.Text;
using ClearDesk.GatewayProtocol;
using Microsoft.AspNetCore.Http.Features;

namespace Aurora.Gateway;

// Website cookies are independent of desktop credentials and never persist.
public sealed class AdminAccess(string key, AccountStore accounts, TimeProvider? clock = null)
{
    private sealed record Session(string Csrf, DateTimeOffset Expires, AdministratorIdentity? Administrator);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<string, DateTimeOffset> _tickets = [];
    private readonly Dictionary<string, Session> _sessions = [];
    private readonly object _gate = new();
    private const string Cookie = "aurora_admin";
    public static string Bearer(HttpContext context)
    {
        var value = context.Request.Headers.Authorization.ToString();
        return value.StartsWith("Bearer ", StringComparison.Ordinal) && value.Length <= 512 ? value[7..] : "";
    }
    private bool IsKey(string supplied) => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(supplied)), SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    private static GatewayFailure Unauthorized() => new(401, "admin_unauthorized", "请使用管理员用户名和密码登录。");
    public Task Authorize(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments("/admin")) return next(context);
        var host = context.Request.Host.Host;
        if (context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote) ||
            !(host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address)))
            throw Unauthorized();
        context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = context.Request.Path.StartsWithSegments("/admin/provider") ? ProviderSettings.MaximumBytes : 4096;
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        var path = context.Request.Path.Value;
        if (HttpMethods.IsGet(context.Request.Method) && path is "/admin" or "/admin/" or "/admin/app.js" or "/admin/style.css" or "/admin/logo.svg") return next(context);
        var bearer = IsKey(Bearer(context));
        if (path is "/admin/login-ticket" or "/admin/setup-status") { if (!bearer) throw Unauthorized(); return next(context); }
        if (path is "/admin/login" or "/admin/bootstrap") { RequireOrigin(context); return next(context); }
        // Existing trusted local maintenance scripts remain separate from browser login.
        if (bearer) return next(context);
        lock (_gate)
        {
            Prune();
            if (!_sessions.TryGetValue(context.Request.Cookies[Cookie] ?? "", out var session)) throw Unauthorized();
            if (session.Administrator is { } identity)
            {
                if (!accounts.IsAdministrator(identity)) { _sessions.Remove(context.Request.Cookies[Cookie]!); throw Unauthorized(); }
            }
            else if (accounts.HasAdministrator || path is not ("/admin/setup" or "/admin/session" or "/admin/logout")) throw Unauthorized();
            context.Items["admin_csrf"] = session.Csrf;
            context.Items["admin_identity"] = session.Administrator;
            if (!HttpMethods.IsGet(context.Request.Method))
            {
                RequireOrigin(context);
                if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(context.Request.Headers["X-Aurora-CSRF"].ToString()), Encoding.UTF8.GetBytes(session.Csrf)))
                    throw new GatewayFailure(403, "csrf", "页面已过期，请刷新后重试。");
            }
        }
        return next(context);
    }
    private static void RequireOrigin(HttpContext context)
    {
        if (context.Request.Headers.Origin.ToString() != $"{context.Request.Scheme}://{context.Request.Host}" ||
            context.Request.Headers["Sec-Fetch-Site"].ToString() is "cross-site")
            throw new GatewayFailure(403, "origin", "拒绝跨站管理请求。");
    }
    private void Prune()
    {
        var now = _clock.GetUtcNow();
        foreach (var id in _tickets.Where(p => p.Value <= now).Select(p => p.Key).ToArray()) _tickets.Remove(id);
        foreach (var id in _sessions.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToArray()) _sessions.Remove(id);
    }
    public object Ticket()
    {
        lock (_gate)
        {
            if (accounts.HasAdministrator) throw new GatewayFailure(409, "admin_initialized", "管理员已设置，请使用用户名和密码登录。");
            Prune();
            if (_tickets.Count >= 128) throw new GatewayFailure(429, "busy", "首次设置票据过多，请稍后重试。");
            var ticket = TokenLedger.Secret(); _tickets[ticket] = _clock.GetUtcNow().AddSeconds(30);
            return new { ticket };
        }
    }
    public object Bootstrap(HttpContext context, BootstrapRequest request)
    {
        lock (_gate)
        {
            Prune();
            if (accounts.HasAdministrator || request.Ticket is null || !_tickets.Remove(request.Ticket)) throw Unauthorized();
            return Issue(context, null);
        }
    }
    public object Login(HttpContext context, AccountLoginRequest request)
    {
        var identity = accounts.AuthenticateAdministrator(request, context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        lock (_gate) { Prune(); return Issue(context, identity); }
    }
    public object Setup(HttpContext context, AccountLoginRequest request)
    {
        lock (_gate)
        {
            Prune();
            // A concurrent first setup must not grant a second administrator.
            if (accounts.HasAdministrator) throw new GatewayFailure(409, "admin_initialized", "管理员已设置，请使用用户名和密码登录。");
            var cookie = context.Request.Cookies[Cookie] ?? "";
            if (!_sessions.TryGetValue(cookie, out var session) || session.Administrator is not null) throw Unauthorized();
            var identity = accounts.CreateFirstAdministrator(request);
            return Issue(context, identity);
        }
    }
    internal void SignInPortal(HttpContext context, AdministratorIdentity identity)
    {
        if (!accounts.IsAdministrator(identity)) throw Unauthorized();
        lock (_gate) { Prune(); _ = Issue(context, identity); }
    }
    private object Issue(HttpContext context, AdministratorIdentity? identity)
    {
        _sessions.Remove(context.Request.Cookies[Cookie] ?? "");
        if (_sessions.Count >= 128) throw new GatewayFailure(429, "busy", "管理会话过多，请稍后重试。");
        var duration = identity is null ? TimeSpan.FromMinutes(10) : TimeSpan.FromHours(8);
        var id = TokenLedger.Secret(); var session = new Session(TokenLedger.Secret(), _clock.GetUtcNow().Add(duration), identity);
        _sessions[id] = session;
        context.Response.Cookies.Append(Cookie, id, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict,
            Secure = context.Request.IsHttps, Path = "/admin", MaxAge = duration, IsEssential = true });
        return new { csrf = session.Csrf, username = identity?.Username, setup = identity is null };
    }
    public void Logout(HttpContext context)
    {
        lock (_gate) _sessions.Remove(context.Request.Cookies[Cookie] ?? "");
        context.Response.Cookies.Delete(Cookie, new CookieOptions { Path = "/admin" });
    }
}
public sealed record BootstrapRequest(string Ticket) { public override string ToString() => "Aurora首次设置（票据已隐藏）"; }
