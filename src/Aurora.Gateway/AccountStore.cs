using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Aurora.Gateway;

// Account passwords/sessions stay separate from quota, provider keys and desktop tools.
public sealed class AccountStore
{
    private sealed record Session(string Hash, DateTimeOffset ExpiresAt);
    private sealed record Account(string Id, string Username, string PasswordHash, string TokenId, bool Enabled,
        DateTimeOffset CreatedAt, Session[] Sessions, int Failures = 0, DateTimeOffset? LockedUntil = null);
    private sealed record Document(int Version, Account[] Accounts);
    private sealed record Attempts(DateTimeOffset Since, int Count);
    private readonly string _path;
    private readonly TokenLedger _ledger;
    private readonly TimeProvider _clock;
    private readonly PasswordHasher<object> _hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 210000 }));
    private readonly string _dummyHash;
    private readonly object _gate = new();
    private readonly Dictionary<string, Attempts> _sources = new(StringComparer.Ordinal);
    private Account[] _accounts;
    public AccountStore(string directory, TokenLedger ledger, TimeProvider? clock = null)
    {
        _path = Path.Combine(directory, "accounts.json"); _ledger = ledger; _clock = clock ?? TimeProvider.System;
        _dummyHash = _hasher.HashPassword(this, TokenLedger.Secret());
        if (File.Exists(_path) && new FileInfo(_path).Length > 2_097_152) throw new InvalidDataException("账号文件过大，拒绝重置。");
        var document = File.Exists(_path) ? JsonSerializer.Deserialize<Document>(File.ReadAllBytes(_path), JsonData.Options) : new(1, []);
        if (document is not { Version: 1, Accounts.Length: <= 1000 } || document.Accounts.Any(account => account is null ||
            account.Id is not { Length: 32 } || account.Username != AccountProtocol.Username(account.Username) || !ValidHash(account.PasswordHash) ||
            account.TokenId is not { Length: 32 } || account.Sessions is not { Length: <= 5 } || account.Sessions.Any(session =>
                session is null || session.Hash is not { Length: 64 } || !session.Hash.All(char.IsAsciiHexDigit)) || account.Failures is < 0 or > 5) ||
            document.Accounts.Select(account => account.Username).Distinct().Count() != document.Accounts.Length ||
            document.Accounts.Select(account => account.Id).Distinct().Count() != document.Accounts.Length ||
            document.Accounts.Select(account => account.TokenId).Distinct().Count() != document.Accounts.Length ||
            document.Accounts.SelectMany(account => account.Sessions).Select(session => session.Hash).Distinct().Count() != document.Accounts.Sum(account => account.Sessions.Length))
            throw new InvalidDataException("账号文件无效，拒绝清空或重置密码。");
        _accounts = document.Accounts;
    }
    private static bool ValidHash(string value)
    {
        try
        {
            var bytes = Convert.FromBase64String(value);
            return bytes.Length == 61 && bytes[0] == 1 && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1, 4)) == 2 &&
                BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(5, 4)) is >= 100000 and <= 1000000 &&
                BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(9, 4)) == 16;
        }
        catch (Exception error) when (error is FormatException or ArgumentException) { return false; }
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static AccountInfo Info(Account account) => new(account.Id, account.Username, account.TokenId, account.Enabled, account.CreatedAt);
    private static GatewayFailure Unauthorized() => new(401, "login_failed", "用户名或密码不正确，或账号已停用。");
    public AccountInfo[] List() { lock (_gate) return _accounts.Select(Info).ToArray(); }
    public AccountInfo Create(CreateAccountRequest input)
    {
        var name = AccountProtocol.Username(input.Username); AccountProtocol.Password(input.Password);
        lock (_gate)
        {
            if (_accounts.Length >= 1000 || _accounts.Any(account => account.Username == name || account.TokenId == input.TokenId))
                throw new GatewayFailure(409, "account_exists", "用户名已存在，或该额度已关联其他账号。");
            _ = _ledger.AccessById(input.TokenId);
            var account = new Account(Guid.NewGuid().ToString("N"), name, _hasher.HashPassword(this, input.Password), input.TokenId, true, _clock.GetUtcNow(), []);
            Commit([.. _accounts, account]); return Info(account);
        }
    }
    public AccountInfo Update(string id, AccountUpdate input)
    {
        if (input.Password is not null) AccountProtocol.Password(input.Password);
        if (input.Password is null && input.Enabled is null) throw new ArgumentException("没有可更新的账号字段。");
        lock (_gate)
        {
            var index = Array.FindIndex(_accounts, account => account.Id == id);
            if (index < 0) throw new GatewayFailure(404, "account_missing", "账号不存在。");
            var previous = _accounts[index]; var next = _accounts.ToArray();
            next[index] = previous with { PasswordHash = input.Password is null ? previous.PasswordHash : _hasher.HashPassword(this, input.Password),
                Enabled = input.Enabled ?? previous.Enabled, Sessions = input.Password is not null || input.Enabled == false ? [] : previous.Sessions,
                Failures = 0, LockedUntil = null };
            Commit(next); return Info(next[index]);
        }
    }
    private void Limit(string source)
    {
        var now = _clock.GetUtcNow();
        foreach (var key in _sources.Where(item => now - item.Value.Since >= TimeSpan.FromMinutes(5)).Select(item => item.Key).ToArray()) _sources.Remove(key);
        foreach (var key in new[] { "all", source })
        {
            var bucket = _sources.GetValueOrDefault(key) ?? new(now, 0);
            if (bucket.Count >= (key == "all" ? 100 : 20) || _sources.Count >= 2048 && !_sources.ContainsKey(key))
                throw new GatewayFailure(429, "login_rate", "登录尝试过多，请稍后重试。");
            _sources[key] = bucket with { Count = bucket.Count + 1 };
        }
    }
    public AccountLoginReply Login(AccountLoginRequest input, string source)
    {
        var name = AccountProtocol.Username(input.Username); AccountProtocol.Password(input.Password);
        lock (_gate)
        {
            Limit(source); var now = _clock.GetUtcNow(); var index = Array.FindIndex(_accounts, account => account.Username == name);
            var account = index < 0 ? null : _accounts[index];
            if (account?.LockedUntil > now) throw new GatewayFailure(429, "account_locked", "登录尝试过多，请稍后重试。");
            var result = _hasher.VerifyHashedPassword(this, account?.PasswordHash ?? _dummyHash, input.Password);
            if (account is null || !account.Enabled || result == PasswordVerificationResult.Failed)
            {
                if (account is { Enabled: true })
                {
                    var failures = account.LockedUntil <= now ? 1 : Math.Min(5, account.Failures + 1);
                    var next = _accounts.ToArray(); next[index] = account with { Failures = failures, LockedUntil = failures >= 5 ? now.AddMinutes(5) : null };
                    Commit(next);
                }
                throw Unauthorized();
            }
            LedgerAccess access;
            try { access = _ledger.AccessById(account.TokenId); } catch (GatewayFailure) { throw Unauthorized(); }
            var raw = AccountProtocol.SessionPrefix + TokenLedger.Secret();
            var expiry = new[] { now.AddDays(30), _ledger.Inspect(access).ExpiresAt }.Min();
            var updated = account with { Sessions = [.. account.Sessions.Where(session => session.ExpiresAt > now).OrderBy(session => session.ExpiresAt).TakeLast(4), new(Hash(raw), expiry)],
                Failures = 0, LockedUntil = null, PasswordHash = result == PasswordVerificationResult.SuccessRehashNeeded ? _hasher.HashPassword(this, input.Password) : account.PasswordHash };
            var values = _accounts.ToArray(); values[index] = updated; Commit(values);
            return new(raw, name, expiry, _ledger.Inspect(access));
        }
    }
    public LedgerAccess Resolve(string credential)
    {
        if (!AccountProtocol.IsSession(credential)) return _ledger.Resolve(credential);
        var hash = Hash(credential); var now = _clock.GetUtcNow();
        lock (_gate)
        {
            var account = _accounts.SingleOrDefault(account => account.Enabled && account.Sessions.Any(session => session.ExpiresAt > now &&
                CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(session.Hash), Encoding.ASCII.GetBytes(hash))));
            if (account is null) throw Unauthorized();
            return _ledger.AccessById(account.TokenId);
        }
    }
    public void Logout(string credential)
    {
        if (!AccountProtocol.IsSession(credential)) return;
        var hash = Hash(credential);
        lock (_gate)
        {
            var next = _accounts.Select(account => account with { Sessions = account.Sessions.Where(session => session.Hash != hash).ToArray() }).ToArray();
            if (next.Zip(_accounts).Any(pair => pair.First.Sessions.Length != pair.Second.Sessions.Length)) Commit(next);
        }
    }
    private void Commit(Account[] next)
    {
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                JsonSerializer.Serialize(output, new Document(1, next), JsonData.Options); output.Flush(true);
            }
            File.Move(temporary, _path, true); _accounts = next;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
