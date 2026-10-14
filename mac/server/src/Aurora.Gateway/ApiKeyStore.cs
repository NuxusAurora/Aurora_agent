using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

// Keys grant access to an existing account quota. They never create quotas or sessions.
public sealed class ApiKeyStore
{
    private sealed record Entry(string Id, string Name, string Hash, string Suffix, DesktopAccountIdentity Owner,
        DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, bool Revoked = false);
    private sealed record Document(int Version, Entry[] Keys);
    private readonly string _path;
    private readonly AccountStore _accounts;
    private readonly TokenLedger _ledger;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private Entry[] _entries;
    public ApiKeyStore(string directory, AccountStore accounts, TokenLedger ledger, TimeProvider? clock = null)
    {
        _path = Path.Combine(directory, "api-keys.json"); _accounts = accounts; _ledger = ledger; _clock = clock ?? TimeProvider.System;
        if (File.Exists(_path) && new FileInfo(_path).Length > 8_388_608) throw new InvalidDataException("API key文件过大，拒绝重置。");
        var document = File.Exists(_path) ? JsonSerializer.Deserialize<Document>(File.ReadAllBytes(_path), JsonData.Options) : new(1, []);
        if (document is not { Version: 1, Keys.Length: <= 20000 } || document.Keys.Any(e => e is null ||
            e.Id is not { Length: 32 } || !e.Id.All(char.IsAsciiHexDigit) || e.Name is not { Length: >= 1 and <= 80 } || e.Name.Any(char.IsControl) ||
            e.Hash is not { Length: 64 } || !e.Hash.All(char.IsAsciiHexDigit) || e.Suffix is not { Length: 4 } ||
            e.Owner is not { Id.Length: 32, Revision: >= 0 } || e.ExpiresAt <= e.CreatedAt) ||
            document.Keys.Select(e => e.Id).Distinct().Count() != document.Keys.Length ||
            document.Keys.Select(e => e.Hash).Distinct().Count() != document.Keys.Length)
            throw new InvalidDataException("API key文件无效，拒绝清空。");
        _entries = document.Keys;
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static GatewayFailure Unauthorized() => new(401, "api_key_invalid", "API key无效、已到期或已撤销。");
    private ApiKeyInfo Info(Entry e, DesktopAccountIdentity owner, UsageEvent[] usage) => new(e.Id, e.Name,
        ApiKeyProtocol.Prefix + "••••" + e.Suffix, e.CreatedAt, e.ExpiresAt,
        usage.Where(u => u.ApiKeyId == e.Id).Select(u => (DateTimeOffset?)u.At).Max(),
        e.Revoked || e.Owner.Revision != owner.Revision || e.ExpiresAt <= _clock.GetUtcNow());
    public ApiKeyInfo[] List(DesktopAccountIdentity owner)
    {
        var profile = _accounts.Profile(owner); var usage = _ledger.Activity(_ledger.AccessById(profile.Quota.Id));
        lock (_gate) return _entries.Where(e => e.Owner.Id == owner.Id).Select(e => Info(e, owner, usage)).OrderByDescending(e => e.CreatedAt).ToArray();
    }
    public IssuedApiKey Create(DesktopAccountIdentity owner, CreateApiKeyRequest input)
    {
        var name = input.Name?.Trim();
        if (name is not { Length: >= 1 and <= 80 } || name.Any(char.IsControl)) throw new ArgumentException("名称需为1至80个字符。");
        lock (_gate)
        {
            var profile = _accounts.Profile(owner);
            var now = _clock.GetUtcNow();
            // Expired/revoked key metadata may be compacted when its owner creates a replacement.
            // Settlement history owns its name/ID independently and is never removed here.
            var retained = _entries.Where(e => e.Owner.Id != owner.Id || !e.Revoked && e.ExpiresAt > now && e.Owner.Revision == owner.Revision).ToArray();
            if (retained.Count(e => e.Owner.Id == owner.Id) >= 20 || retained.Length >= 20000)
                throw new GatewayFailure(409, "api_key_limit", "API key数量已达上限（每账号20个有效key）。");
            var key = ApiKeyProtocol.Prefix + TokenLedger.Secret();
            var entry = new Entry(Guid.NewGuid().ToString("N"), name, Hash(key), key[^4..], owner, now,
                new[] { now.AddDays(365), profile.Quota.ExpiresAt }.Min());
            Commit([.. retained, entry]); return new(key, Info(entry, owner, []));
        }
    }
    public void Revoke(DesktopAccountIdentity owner, string id)
    {
        lock (_gate)
        {
            _ = _accounts.Profile(owner);
            var index = Array.FindIndex(_entries, e => e.Id == id && e.Owner.Id == owner.Id);
            if (index < 0) throw new GatewayFailure(404, "api_key_missing", "API key不存在。");
            if (_entries[index].Revoked) return;
            var next = _entries.ToArray(); next[index] = next[index] with { Revoked = true }; Commit(next);
        }
    }
    public LedgerAccess Resolve(string credential)
    {
        if (!ApiKeyProtocol.IsKey(credential)) throw Unauthorized(); var hash = Hash(credential);
        lock (_gate)
        {
            var entry = _entries.SingleOrDefault(e => CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(e.Hash), Encoding.ASCII.GetBytes(hash)));
            if (entry is null || entry.Revoked || entry.ExpiresAt <= _clock.GetUtcNow()) throw Unauthorized();
            try
            {
                var profile = _accounts.Profile(entry.Owner);
                return new(profile.Quota.Id, "api_key", entry.Id, entry.Name);
            }
            catch (GatewayFailure) { throw Unauthorized(); }
        }
    }
    private void Commit(Entry[] next)
    {
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                JsonSerializer.Serialize(file, new Document(1, next), JsonData.Options);
                if (file.Length > 8_388_608) throw new InvalidDataException("API key文件已达存储上限。");
                file.Flush(true);
            }
            File.Move(temporary, _path, true); _entries = next;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

// Composition only: engine/tools continue receiving the same trusted quota identity.
public sealed class GatewayCredentials(AccountStore accounts, ApiKeyStore keys)
{
    public LedgerAccess Resolve(string credential) => ApiKeyProtocol.IsKey(credential) ? keys.Resolve(credential) : accounts.Resolve(credential);
}
