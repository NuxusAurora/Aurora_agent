using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public sealed record PortalSubject(string Subject, string Session)
{ public override string ToString() => "Portal identity (redacted)"; }
public sealed record PortalBind(string Subject, string Session, string Username, string Password)
{ public override string ToString() => "Portal binding (credentials redacted)"; }
public sealed record PortalTicket(string Subject, string Session, string Target, string? Request = null);
public sealed record PortalRevocation(string Subject, long Sequence);
public sealed record PortalOwnerSync(string? Owner, long Version);
public sealed record PortalConsume(string Subject, string Session, string Code)
{ public override string ToString() => "Portal authorization (redacted)"; }

// Account binding and one-use authorization only; the portal owns its own sessions.
public sealed class PortalSso
{
    private sealed record Binding(string Subject, AdministratorIdentity Identity);
    private sealed record Pending(string Subject, string Session, AdministratorIdentity Identity,
        string Target, string? Request, DateTimeOffset Expires);
    private readonly AccountStore _accounts;
    private readonly TimeProvider _clock;
    private readonly string _secret;
    private readonly string _path;
    private readonly object _gate = new();
    private Binding[] _bindings;
    private readonly Dictionary<string, Pending> _pending = [];
    public PortalSso(string directory, string secret, AccountStore accounts, TimeProvider? clock = null)
    {
        _accounts = accounts; _clock = clock ?? TimeProvider.System; _secret = secret;
        _path = Path.Combine(directory, "portal-bindings.json");
        _bindings = File.Exists(_path) ? JsonSerializer.Deserialize<Binding[]>(File.ReadAllBytes(_path), JsonData.Options)
            ?? throw new InvalidDataException("Invalid portal bindings") : [];
        if (_bindings.Select(b => b.Subject).Distinct().Count() != _bindings.Length ||
            _bindings.Select(b => b.Identity.Id).Distinct().Count() != _bindings.Length)
            throw new InvalidDataException("Duplicate portal bindings");
    }
    public void RequireBridge(HttpContext context)
    {
        var supplied = context.Request.Headers["X-Aurora-Portal-Bridge"].ToString();
        if (_secret.Length < 43 || context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(supplied)), SHA256.HashData(Encoding.UTF8.GetBytes(_secret))))
            throw new GatewayFailure(403, "portal_bridge", "拒绝该请求。");
    }
    private static void Validate(PortalSubject value)
    {
        if (!Guid.TryParseExact(value.Subject, "D", out _) || !BrowserLoginProtocol.ValidSecret(value.Session))
            throw new ArgumentException("网站身份无效。");
    }
    private AdministratorIdentity Read(string subject)
    {
        if (Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE") == "true") return _accounts.EnsureSpace(subject);
        var identity = _bindings.SingleOrDefault(b => b.Subject == subject)?.Identity;
        if (identity is null || !_accounts.PortalIdentityValid(identity))
            throw new GatewayFailure(409, "portal_binding", "请先绑定或重新验证 Aurora 账号。");
        return identity;
    }
    public object Status(PortalSubject value)
    {
        Validate(value);
        if (Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE") == "true")
        {
            var cached = Environment.GetEnvironmentVariable("AURORA_LOCAL_SPACE_SESSIONS") == "true"
                ? _accounts.CachedSpaceIdentity(value.Subject) : null;
            return cached is null ? Ensure(value) : new { bound = true, account_id = cached.Id,
                username = cached.Username, administrator = _accounts.IsAdministrator(cached) };
        }
        lock (_gate)
        {
            var identity = _bindings.SingleOrDefault(b => b.Subject == value.Subject)?.Identity;
            if (identity is null || !_accounts.PortalIdentityValid(identity)) return new { bound = false };
            return new { bound = true, username = identity.Username, administrator = _accounts.IsAdministrator(identity) };
        }
    }
    public object Ensure(PortalSubject value)
    {
        Validate(value);
        var identity = _accounts.EnsureSpace(value.Subject);
        return new { bound = true, account_id = identity.Id, username = identity.Username, administrator = _accounts.IsAdministrator(identity) };
    }
    public object Bind(PortalBind value)
    {
        if (Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE") == "true") throw new GatewayFailure(410, "space_only", "请使用Aurora空间账号。");
        Validate(new(value.Subject, value.Session));
        // Existing account lockout and password verification remain authoritative.
        var identity = _accounts.AuthenticatePortal(new(value.Username, value.Password), "portal:" + value.Subject);
        lock (_gate)
        {
            var prior = _bindings.SingleOrDefault(b => b.Subject == value.Subject);
            if (prior is not null && prior.Identity.Id != identity.Id || _bindings.Any(b => b.Subject != value.Subject && b.Identity.Id == identity.Id))
                throw new GatewayFailure(409, "portal_binding_conflict", "账号已绑定，不能替换其他账号。");
            if (prior is null && _bindings.Length >= 1000) throw new GatewayFailure(429, "busy", "绑定数量已达上限。");
            var next = _bindings.Where(b => b.Subject != value.Subject).Append(new Binding(value.Subject, identity)).ToArray();
            var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    JsonSerializer.Serialize(file, next, JsonData.Options); file.Flush(true);
                }
                File.Move(temp, _path, true); _bindings = next;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return Status(new(value.Subject, value.Session));
        }
    }
    public object Issue(PortalTicket value)
    {
        Validate(new(value.Subject, value.Session));
        if (value.Target is not ("client" or "admin") || value.Request is not null && !BrowserLoginProtocol.ValidSecret(value.Request))
            throw new ArgumentException("授权目标无效。");
        lock (_gate)
        {
            var identity = Read(value.Subject);
            if (value.Target == "admin" && !_accounts.IsAdministrator(identity)) throw new GatewayFailure(403, "portal_admin", "需要 Aurora 管理员权限。");
            foreach (var key in _pending.Where(p => p.Value.Expires <= _clock.GetUtcNow()).Select(p => p.Key).ToArray()) _pending.Remove(key);
            if (_pending.Count >= 512) throw new GatewayFailure(429, "busy", "授权请求过多，请稍后重试。");
            var code = TokenLedger.Secret();
            _pending.Add(Hash(code), new(value.Subject, value.Session, identity, value.Target, value.Request, _clock.GetUtcNow().AddSeconds(30)));
            return new { code };
        }
    }
    private static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    public object Consume(HttpContext context, PortalConsume value, ClientAccess client, AdminAccess admin)
    {
        Validate(new(value.Subject, value.Session));
        if (!BrowserLoginProtocol.ValidSecret(value.Code)) throw new ArgumentException("授权码无效。");
        lock (_gate)
        {
            var key = Hash(value.Code);
            if (!_pending.TryGetValue(key, out var pending) || pending.Subject != value.Subject || pending.Session != value.Session || pending.Expires <= _clock.GetUtcNow())
                throw new GatewayFailure(401, "portal_code", "授权已失效，请重试。");
            _pending.Remove(key);
            var identity = Environment.GetEnvironmentVariable("AURORA_LOCAL_SPACE_SESSIONS") == "true"
                && Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE") == "true"
                ? _accounts.CachedSpaceIdentity(value.Subject) : Read(value.Subject);
            if (identity is null) throw new GatewayFailure(401, "portal_code", "账号已变化，请重新验证。");
            if (identity != pending.Identity) throw new GatewayFailure(401, "portal_code", "账号已变化，请重新验证。");
            // The authenticated loopback bridge terminates at the site's HTTPS origin.
            context.Request.Scheme = "https";
            if (pending.Target == "admin") admin.SignInPortal(context, identity);
            else client.SignIn(context, new(identity.Id, identity.Revision));
            var redirect = pending.Target == "admin" ? "/admin/" : "/client/" + (pending.Request is null ? "" : "?request=" + Uri.EscapeDataString(pending.Request));
            return new { redirect };
        }
    }
    public static void Map(WebApplication app)
    {
        // Authenticate and bound the body before minimal-API JSON model binding.
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/internal/portal-sso"))
            {
                context.RequestServices.GetRequiredService<PortalSso>().RequireBridge(context);
                var limit = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if (limit is not null) limit.MaxRequestBodySize = 8192;
                if (context.Request.ContentLength is > 8192) throw new BadHttpRequestException("请求过大。", 413);
            }
            await next(context);
        });
        var group = app.MapGroup("/internal/portal-sso");
        group.MapPost("/revoke", (PortalRevocation value, AccountStore accounts) =>
        { accounts.RevokeSpace(value.Subject, value.Sequence); return Results.NoContent(); });
        group.MapPost("/owner", (PortalOwnerSync value, AccountStore accounts) =>
        { accounts.SynchronizeSpaceOwner(value.Owner, value.Version); return Results.NoContent(); });
        group.MapPost("/status", (PortalSubject value, PortalSso sso) => sso.Status(value));
        group.MapPost("/bind", (PortalBind value, PortalSso sso) => sso.Bind(value));
        group.MapPost("/ticket", (PortalTicket value, PortalSso sso) => sso.Issue(value));
        group.MapPost("/consume", (HttpContext context, PortalConsume value, PortalSso sso, ClientAccess client, AdminAccess admin) => sso.Consume(context, value, client, admin));
    }
}
