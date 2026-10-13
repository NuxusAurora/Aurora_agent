using System.Security.Cryptography;
using System.Text;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public sealed record BrowserAuthorization(string RedirectUri, DesktopAccountIdentity Identity);

// Short-lived authorization only; passwords and durable sessions belong to AccountStore.
public sealed class BrowserLoginStore(AccountStore accounts, TimeProvider? clock = null)
{
    private sealed record Pending(BrowserLoginStart Input, string Csrf, DateTimeOffset ExpiresAt,
        DesktopAccountIdentity? Identity = null, string? CodeHash = null, DateTimeOffset? CodeExpiresAt = null);
    private sealed record Attempts(DateTimeOffset Since, int Count);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Attempts> _sources = new(StringComparer.Ordinal);
    private static GatewayFailure Gone() => new(410, "authorization_expired", "此次登录已失效，请返回Aurora重新打开网页。");
    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(text)));
    private static bool Same(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));
    private void Prune()
    {
        var now = _clock.GetUtcNow();
        foreach (var id in _pending.Where(p => p.Value.ExpiresAt <= now).Select(p => p.Key).ToArray()) _pending.Remove(id);
        foreach (var source in _sources.Where(p => now - p.Value.Since >= TimeSpan.FromMinutes(5)).Select(p => p.Key).ToArray()) _sources.Remove(source);
    }
    public BrowserLoginStarted Start(BrowserLoginStart input, string source)
    {
        _ = BrowserLoginProtocol.Callback(input.RedirectUri);
        if (!BrowserLoginProtocol.ValidSecret(input.State) || !BrowserLoginProtocol.ValidSecret(input.CodeChallenge)) throw new ArgumentException("登录校验参数无效。");
        lock (_gate)
        {
            Prune(); var bucket = _sources.GetValueOrDefault(source) ?? new(_clock.GetUtcNow(), 0);
            if (_pending.Count >= 128 || bucket.Count >= 20 || _sources.Count >= 2048 && !_sources.ContainsKey(source))
                throw new GatewayFailure(429, "authorization_rate", "登录尝试过多，请稍后重试。");
            _sources[source] = bucket with { Count = bucket.Count + 1 };
            var id = BrowserLoginProtocol.Secret(); var expires = _clock.GetUtcNow().AddMinutes(5);
            _pending.Add(id, new(input, BrowserLoginProtocol.Secret(), expires)); return new(id, expires);
        }
    }
    private Pending Read(string id)
    {
        Prune();
        if (!BrowserLoginProtocol.ValidSecret(id) || !_pending.TryGetValue(id, out var value) || value.Identity is not null) throw Gone();
        return value;
    }
    public string PageCsrf(string id) { lock (_gate) return Read(id).Csrf; }
    public string Authorize(BrowserLoginAuthorize input, string source) => AuthorizeAccount(input, source).RedirectUri;
    public BrowserAuthorization AuthorizeAccount(BrowserLoginAuthorize input, string source, bool register = false)
    {
        lock (_gate)
        {
            var pending = Read(input.RequestId);
            if (!BrowserLoginProtocol.ValidSecret(input.Csrf) || !Same(input.Csrf, pending.Csrf)) throw new GatewayFailure(403, "authorization_csrf", "请刷新登录网页后重试。");
            var identity = register ? accounts.Register(new(input.Username, input.Password), source) : accounts.AuthenticateDesktop(new(input.Username, input.Password), source);
            return Publish(input.RequestId, pending, identity);
        }
    }
    internal BrowserAuthorization AuthorizeIdentity(string requestId, DesktopAccountIdentity identity)
    {
        lock (_gate)
        {
            var pending = Read(requestId); _ = accounts.Profile(identity);
            return Publish(requestId, pending, identity);
        }
    }
    private BrowserAuthorization Publish(string requestId, Pending pending, DesktopAccountIdentity identity)
    {
        // Authentication/storage can take time; recheck lifetime before publishing authorization.
        if (pending.ExpiresAt <= _clock.GetUtcNow()) throw Gone();
        var code = BrowserLoginProtocol.Secret();
        _pending[requestId] = pending with { Identity = identity, CodeHash = Hash(code), CodeExpiresAt = _clock.GetUtcNow().AddMinutes(1) };
        return new(pending.Input.RedirectUri + "?code=" + code + "&state=" + pending.Input.State, identity);
    }
    public AccountLoginReply Exchange(BrowserLoginExchange input)
    {
        lock (_gate)
        {
            Prune();
            if (!BrowserLoginProtocol.ValidSecret(input.RequestId) || !_pending.TryGetValue(input.RequestId, out var pending) || pending.Identity is null ||
                pending.CodeExpiresAt <= _clock.GetUtcNow() || !BrowserLoginProtocol.ValidSecret(input.Code) || !BrowserLoginProtocol.ValidSecret(input.CodeVerifier) ||
                !Same(Hash(input.Code), pending.CodeHash!) || !Same(BrowserLoginProtocol.Challenge(input.CodeVerifier), pending.Input.CodeChallenge)) throw Gone();
            _pending.Remove(input.RequestId); // Consume before issuance: failed account/quota validation cannot replay.
            return accounts.IssueSession(pending.Identity);
        }
    }
}
