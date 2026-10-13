using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http.Features;

namespace Aurora.Gateway;

// Sessions never persist; restarting the service requires a new SSH-authorized login.
public sealed class AdminAccess(string key, TimeProvider? clock = null)
{
    private sealed record Session(string Csrf, DateTimeOffset Expires);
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
    private static GatewayFailure Unauthorized() => new(401, "admin_unauthorized", "请通过SSH管理入口重新登录。");
    public Task Authorize(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments("/admin")) return next(context);
        var host = context.Request.Host.Host;
        if (context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote) ||
            !(host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address)))
            throw Unauthorized();
        context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = 4096;
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        var path = context.Request.Path.Value;
        if (HttpMethods.IsGet(context.Request.Method) && path is "/admin" or "/admin/" or "/admin/app.js" or "/admin/style.css" or "/admin/logo.svg") return next(context);
        var bearer = IsKey(Bearer(context));
        if (path == "/admin/login-ticket") { if (!bearer) throw Unauthorized(); return next(context); }
        if (path == "/admin/login") { RequireOrigin(context); return next(context); }
        if (bearer) return next(context);
        lock (_gate)
        {
            Prune();
            if (!_sessions.TryGetValue(context.Request.Cookies[Cookie] ?? "", out var session)) throw Unauthorized();
            context.Items["admin_csrf"] = session.Csrf;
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
            Prune();
            if (_tickets.Count >= 128) throw new GatewayFailure(429, "busy", "登录票据过多，请稍后重试。");
            var ticket = TokenLedger.Secret(); _tickets[ticket] = _clock.GetUtcNow().AddSeconds(30);
            return new { ticket };
        }
    }
    public object Login(HttpContext context, LoginRequest request)
    {
        lock (_gate)
        {
            Prune();
            if (request.Ticket is null || !_tickets.Remove(request.Ticket)) throw Unauthorized();
            if (_sessions.Count >= 128) throw new GatewayFailure(429, "busy", "管理会话过多，请稍后重试。");
            var id = TokenLedger.Secret(); var session = new Session(TokenLedger.Secret(), _clock.GetUtcNow().AddHours(8));
            _sessions[id] = session;
            context.Response.Cookies.Append(Cookie, id, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict,
                Secure = context.Request.IsHttps, Path = "/admin", MaxAge = TimeSpan.FromHours(8), IsEssential = true });
            return new { csrf = session.Csrf };
        }
    }
    public void Logout(HttpContext context)
    {
        lock (_gate) _sessions.Remove(context.Request.Cookies[Cookie] ?? "");
        context.Response.Cookies.Delete(Cookie, new CookieOptions { Path = "/admin" });
    }
}
public sealed record LoginRequest(string Ticket);
