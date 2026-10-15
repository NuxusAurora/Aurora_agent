using System.Security.Cryptography;
using System.Text;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

// Browser account sessions never contain or expose desktop bearer credentials.
public sealed class ClientAccess(AccountStore accounts, TimeProvider? clock = null)
{
    private const string CookieName = "aurora_client";
    private sealed record Session(DesktopAccountIdentity Identity, string Csrf, DateTimeOffset ExpiresAt);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();
    private readonly Dictionary<string, Session> _sessions = new(StringComparer.Ordinal);
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static GatewayFailure Unauthorized() => new(401, "client_session", "登录已失效，请重新登录。");
    private void Prune()
    {
        foreach (var key in _sessions.Where(s => s.Value.ExpiresAt <= _clock.GetUtcNow()).Select(s => s.Key).ToArray()) _sessions.Remove(key);
    }
    public void SignIn(HttpContext context, DesktopAccountIdentity identity)
    {
        _ = accounts.Profile(identity);
        lock (_gate)
        {
            Prune();
            if (context.Request.Cookies.TryGetValue(CookieName, out var previous)) _sessions.Remove(Hash(previous));
            if (_sessions.Count >= 512) _sessions.Remove(_sessions.MinBy(s => s.Value.ExpiresAt).Key);
            var secret = TokenLedger.Secret(); var session = new Session(identity, TokenLedger.Secret(), _clock.GetUtcNow().AddHours(8));
            _sessions.Add(Hash(secret), session);
            context.Response.Cookies.Append(CookieName, secret, new CookieOptions
            { HttpOnly = true, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = TimeSpan.FromHours(8) });
        }
    }
    private Session Read(HttpContext context)
    {
        var raw = context.Request.Cookies[CookieName];
        if (raw is not { Length: 43 }) throw Unauthorized();
        lock (_gate)
        {
            Prune(); var key = Hash(raw);
            if (!_sessions.TryGetValue(key, out var session)) throw Unauthorized();
            try { _ = accounts.Profile(session.Identity); }
            catch (GatewayFailure) { _sessions.Remove(key); throw Unauthorized(); }
            return session;
        }
    }
    public object Profile(HttpContext context)
    {
        var session = Read(context); var profile = accounts.Profile(session.Identity);
        return new { account_id = session.Identity.Id, username = profile.Username, quota = profile.Quota, reminder_threshold = profile.Quota.ReminderThreshold, csrf = session.Csrf, expires_at = session.ExpiresAt };
    }
    public object Usage(HttpContext context, TokenLedger ledger)
    {
        var session = Read(context);
        var profile = accounts.Profile(session.Identity);
        // Quota identity comes only from the verified account; HTTP supplies no selector.
        var events = ledger.Activity(ledger.AccessById(profile.Quota.Id)).Select(e => new
        {
            e.Id, e.At, e.Variant, e.Model, e.Outcome, e.InputTokens, e.OutputTokens, e.ChargedTokens, e.Estimated,
            e.CredentialKind, e.ApiKeyId, e.ApiKeyName
        }).ToArray();
        return new { events, retained_limit = 500, as_of = _clock.GetUtcNow() };
    }
    public TokenReminderSnapshot UpdateReminder(HttpContext context, TokenLedger ledger, ReminderUpdate request)
    {
        var profile = accounts.Profile(Command(context).Identity);
        var quota = ledger.UpdateReminder(ledger.AccessById(profile.Quota.Id), request.ReminderThreshold);
        return new(quota, quota.ReminderThreshold);
    }
    private Session Command(HttpContext context)
    {
        var session = Read(context); var csrf = context.Request.Headers["X-CSRF-Token"].ToString();
        if (csrf.Length != session.Csrf.Length || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(csrf), Encoding.ASCII.GetBytes(session.Csrf)))
            throw new GatewayFailure(403, "client_csrf", "请刷新页面后重试。");
        return session;
    }
    internal DesktopAccountIdentity CommandIdentity(HttpContext context) => Command(context).Identity;
    internal DesktopAccountIdentity ReadIdentity(HttpContext context) => Read(context).Identity;
    public void Logout(HttpContext context)
    {
        _ = Command(context);
        lock (_gate) _sessions.Remove(Hash(context.Request.Cookies[CookieName]!));
        context.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/", Secure = context.Request.IsHttps, HttpOnly = true, SameSite = SameSiteMode.Strict });
    }
}
