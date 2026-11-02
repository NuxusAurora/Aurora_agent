using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Aurora.Gateway;

public sealed record AdministratorIdentity(string Id, string Username, int Revision);
public sealed record DesktopAccountIdentity(string Id, int Revision);

// Account passwords/sessions stay separate from quota, provider keys and desktop tools.
public sealed class AccountStore
{
    private sealed record Session(string Hash, DateTimeOffset ExpiresAt);
    private sealed record Account(string Id, string Username, string PasswordHash, string? TokenId, bool Enabled,
        DateTimeOffset CreatedAt, Session[] Sessions, int Failures = 0, DateTimeOffset? LockedUntil = null,
        bool Administrator = false, int Revision = 0, string? SpaceSubject = null, string? SpaceVersion = null, string? DisplayName = null,
        long SpaceSequence = 0, bool SpaceRevoked = false);
    private sealed record Document(int Version, Account[] Accounts, Dictionary<string, long>? SpaceRevocations = null,
        long SpaceOwnerVersion = 0, string? SpaceOwner = null);
    private sealed record Attempts(DateTimeOffset Since, int Count);
    private readonly string _path;
    private readonly TokenLedger _ledger;
    private readonly TimeProvider _clock;
    private readonly PasswordHasher<object> _hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 210000 }));
    private readonly string _dummyHash;
    private readonly object _gate = new();
    private readonly Dictionary<string, Attempts> _sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Attempts> _registrations = new(StringComparer.Ordinal);
    private Account[] _accounts;
    private Dictionary<string, long> _spaceRevocations;
    private long _spaceOwnerGeneration;
    private long _spaceOwnerVersion;
    private string? _spaceOwner;
    private readonly SpaceIdentityAuthority? _space;
    public AccountStore(string directory, TokenLedger ledger, TimeProvider? clock = null, SpaceIdentityAuthority? space = null)
    {
        _path = Path.Combine(directory, "accounts.json"); _ledger = ledger; _clock = clock ?? TimeProvider.System; _space = space;
        _dummyHash = _hasher.HashPassword(this, TokenLedger.Secret());
        if (File.Exists(_path) && new FileInfo(_path).Length > 2_097_152) throw new InvalidDataException("账号文件过大，拒绝重置。");
        var document = File.Exists(_path) ? JsonSerializer.Deserialize<Document>(File.ReadAllBytes(_path), JsonData.Options) : new(1, []);
        if (document is not { Version: 1, Accounts.Length: <= 1000 } || document.Accounts.Any(account => account is null ||
            account.Id is not { Length: 32 } || account.Username != AccountProtocol.Username(account.Username) || !ValidHash(account.PasswordHash) ||
            (account.TokenId is null ? !account.Administrator : account.TokenId.Length != 32) || account.Revision < 0 ||
            account.SpaceSequence < 0 ||
            (account.SpaceSubject is not null && (!Guid.TryParseExact(account.SpaceSubject, "D", out _) || account.SpaceVersion?.Length != 64 || account.DisplayName is not { Length: >= 1 and <= 40 })) ||
            account.Sessions is not { Length: <= 5 } || account.Sessions.Any(session =>
                session is null || session.Hash is not { Length: 64 } || !session.Hash.All(char.IsAsciiHexDigit)) || account.Failures is < 0 or > 5) ||
            document.Accounts.Select(account => account.Username).Distinct().Count() != document.Accounts.Length ||
            document.Accounts.Select(account => account.Id).Distinct().Count() != document.Accounts.Length ||
            document.Accounts.Where(account => account.TokenId is not null).Select(account => account.TokenId).Distinct().Count() != document.Accounts.Count(account => account.TokenId is not null) ||
            document.Accounts.SelectMany(account => account.Sessions).Select(session => session.Hash).Distinct().Count() != document.Accounts.Sum(account => account.Sessions.Length))
            throw new InvalidDataException("账号文件无效，拒绝清空或重置密码。");
        _accounts = document.Accounts;
        _spaceRevocations = document.SpaceRevocations ?? [];
        _spaceOwnerVersion = document.SpaceOwnerVersion; _spaceOwner = document.SpaceOwner;
        if (_spaceOwnerVersion < 0 || _spaceOwner is not null && !Guid.TryParseExact(_spaceOwner, "D", out _))
            throw new InvalidDataException("管理员策略无效，拒绝重置。");
        if (_spaceRevocations.Count > 10000 || _spaceRevocations.Any(p => !Guid.TryParseExact(p.Key, "D", out _) || p.Value <= 0))
            throw new InvalidDataException("撤销记录无效，拒绝重置。");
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
    private static AccountInfo Info(Account account) => new(account.Id, account.DisplayName ?? account.Username, account.TokenId, account.Enabled, account.CreatedAt, account.Administrator);
    private static AdministratorIdentity Identity(Account account) => new(account.Id, account.DisplayName ?? account.Username, account.Revision);
    private void ValidateSpace(Account account)
    {
        if (account.SpaceSubject is null)
        {
            if (Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE") == "true") throw Unauthorized();
            return;
        }
        // Login imports a verified snapshot; async security events revoke it locally.
        // Normal requests never contact the authority or read its database.
        if (account.SpaceRevoked || account.SpaceVersion is not { Length: 64 } ||
            _spaceRevocations.GetValueOrDefault(account.SpaceSubject) > account.SpaceSequence) throw Unauthorized();
        if (Environment.GetEnvironmentVariable("AURORA_LOCAL_SPACE_SESSIONS") != "true")
        {
            var current = (_space ?? throw Unauthorized()).Read(account.SpaceSubject);
            if (current.Version != account.SpaceVersion || current.Administrator != account.Administrator) throw Unauthorized();
        }
    }
    public void RevokeSpace(string subject, long sequence)
    {
        if (!Guid.TryParseExact(subject, "D", out _) || sequence <= 0) throw new ArgumentException("撤销事件无效。");
        lock (_gate)
        {
            var index = Array.FindIndex(_accounts, a => a.SpaceSubject == subject);
            if (sequence <= _spaceRevocations.GetValueOrDefault(subject)) return;
            if (_spaceRevocations.Count >= 10000 && !_spaceRevocations.ContainsKey(subject)) throw new InvalidDataException("撤销记录已满。");
            var revocations = new Dictionary<string, long>(_spaceRevocations) { [subject] = sequence };
            var next = _accounts.ToArray();
            if (index >= 0 && sequence > next[index].SpaceSequence)
                next[index] = next[index] with { SpaceSequence = sequence, SpaceRevoked = true,
                    Revision = checked(next[index].Revision + 1), Sessions = [] };
            Commit(next, revocations);
        }
    }
    public AdministratorIdentity EnsureSpace(string subject)
    {
        if (!Guid.TryParseExact(subject, "D", out var id)) throw new ArgumentException("空间身份无效。");
        long ownerGeneration;
        lock (_gate) ownerGeneration = _spaceOwnerGeneration;
        var current = (_space ?? throw Unauthorized()).Read(subject);
        lock (_gate)
        {
            if (ownerGeneration != _spaceOwnerGeneration) throw Unauthorized();
            if (_spaceOwnerVersion > 0 && current.Administrator != (subject == _spaceOwner)) throw Unauthorized();
            if (current.Sequence < _spaceRevocations.GetValueOrDefault(subject)) throw Unauthorized();
            var index = Array.FindIndex(_accounts, a => a.SpaceSubject == subject);
            if (index >= 0)
            {
                var previous = _accounts[index];
                if (!previous.Enabled) throw Unauthorized();
                if (current.Sequence < previous.SpaceSequence) throw Unauthorized();
                if (previous.SpaceRevoked || previous.SpaceSequence != current.Sequence || previous.SpaceVersion != current.Version || previous.Administrator != current.Administrator || previous.DisplayName != current.Username)
                {
                    var next = _accounts.ToArray();
                    next[index] = previous with { SpaceVersion = current.Version, Administrator = current.Administrator,
                        DisplayName = current.Username, SpaceSequence = current.Sequence, SpaceRevoked = false,
                        Revision = checked(previous.Revision + 1), Sessions = [] };
                    Commit(next);
                }
                return Identity(_accounts[index]);
            }
            if (_accounts.Length >= 1000) throw new GatewayFailure(429, "account_limit", "账号数量已达上限。");
            var name = id.ToString("N");
            if (_accounts.Any(a => a.Id == name || a.Username == name)) throw new GatewayFailure(409, "space_conflict", "空间身份冲突。");
            var quota = _ledger.RegistrationQuota(current.Username);
            var account = new Account(name, name, _hasher.HashPassword(this, TokenLedger.Secret()), quota.Id, true, _clock.GetUtcNow(), [],
                Administrator: current.Administrator, SpaceSubject: subject, SpaceVersion: current.Version, DisplayName: current.Username,
                SpaceSequence: current.Sequence);
            try { Commit([.. _accounts, account]); }
            catch { try { _ledger.DiscardUnusedRegistration(quota.Id); } catch { } throw; }
            return Identity(account);
        }
    }
    public void SynchronizeSpaceOwner(string? owner, long version)
    {
        if (owner == "") owner = null;
        if (version <= 0 || owner is not null && !Guid.TryParseExact(owner, "D", out _)) throw new ArgumentException("管理员身份无效。");
        lock (_gate)
        {
            if (version <= _spaceOwnerVersion) return;
            // The old portal owns this site's owner policy. A config restart pushes
            // it locally; no owner lookup is needed on normal business requests.
            _spaceOwnerGeneration = checked(_spaceOwnerGeneration + 1);
            var next = _accounts.Select(account =>
            {
                if (account.SpaceSubject is null || account.Administrator == (account.SpaceSubject == owner)) return account;
                return account with { Administrator = account.SpaceSubject == owner, SpaceRevoked = true,
                    Revision = checked(account.Revision + 1), Sessions = [] };
            }).ToArray();
            Commit(next, ownerVersion: version, owner: owner);
        }
    }
    private static GatewayFailure Unauthorized() => new(401, "login_failed", "用户名或密码不正确，或账号已停用。");
    public AdministratorIdentity? CachedSpaceIdentity(string subject)
    {
        lock (_gate)
        {
            var account = _accounts.SingleOrDefault(a => a.SpaceSubject == subject && a.Enabled);
            if (account is null || account.SpaceRevoked || _spaceRevocations.GetValueOrDefault(subject) > account.SpaceSequence) return null;
            return Identity(account);
        }
    }
    private void RequireQuota(string id)
    {
        try { _ = _ledger.AccessById(id); }
        catch (GatewayFailure) { throw new GatewayFailure(400, "quota_unavailable", "所选额度无效、已撤销或已到期，请刷新后重新选择。"); }
    }
    public AccountInfo[] List() { lock (_gate) return _accounts.Select(Info).ToArray(); }
    public bool HasAdministrator { get { lock (_gate) return _accounts.Any(account => account.Administrator); } }
    public bool IsAdministrator(AdministratorIdentity identity)
    { lock (_gate) { var account = _accounts.SingleOrDefault(a => a.Id == identity.Id && a.Enabled && a.Administrator && a.Revision == identity.Revision); if (account is null) return false; ValidateSpace(account); return true; } }
    public AdministratorIdentity CreateFirstAdministrator(AccountLoginRequest input)
    {
        lock (_gate)
        {
            if (HasAdministrator) throw new GatewayFailure(409, "admin_initialized", "管理员已设置，请使用用户名和密码登录。");
            var info = Create(new(input.Username, input.Password, Administrator: true));
            return Identity(_accounts.Single(account => account.Id == info.Id));
        }
    }
    public AccountInfo Create(CreateAccountRequest input)
    {
        var name = AccountProtocol.Username(input.Username); AccountProtocol.Password(input.Password);
        lock (_gate)
        {
            if (_accounts.Length >= 1000 || _accounts.Any(account => account.Username == name || input.TokenId is not null && account.TokenId == input.TokenId))
                throw new GatewayFailure(409, "account_exists", "用户名已存在，或该额度已关联其他账号。");
            if (input.TokenId is not null) RequireQuota(input.TokenId);
            else if (!input.Administrator) throw new ArgumentException("客户端账号需关联有效额度。");
            var account = new Account(Guid.NewGuid().ToString("N"), name, _hasher.HashPassword(this, input.Password), input.TokenId, true, _clock.GetUtcNow(), [], Administrator: input.Administrator);
            Commit([.. _accounts, account]); return Info(account);
        }
    }
    public DesktopAccountIdentity Register(AccountLoginRequest input, string source)
    {
        var name = AccountProtocol.Username(input.Username); AccountProtocol.Password(input.Password);
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            foreach (var key in _registrations.Where(p => now - p.Value.Since >= TimeSpan.FromHours(1)).Select(p => p.Key).ToArray()) _registrations.Remove(key);
            foreach (var key in new[] { "all", "source:" + source })
            {
                var bucket = _registrations.GetValueOrDefault(key) ?? new(now, 0);
                if (bucket.Count >= (key == "all" ? 100 : 5) || _registrations.Count >= 2048 && !_registrations.ContainsKey(key))
                    throw new GatewayFailure(429, "registration_rate", "注册尝试过多，请稍后重试。");
                _registrations[key] = bucket with { Count = bucket.Count + 1 };
            }
            if (_accounts.Any(a => a.Username == name)) throw new GatewayFailure(409, "username_exists", "用户名已被使用，请更换用户名或直接登录。");
            if (_accounts.Length >= 1000) throw new GatewayFailure(409, "account_limit", "账号数量已达上限，请联系管理员。");
            var passwordHash = _hasher.HashPassword(this, input.Password);
            var quota = _ledger.RegistrationQuota(name);
            var account = new Account(Guid.NewGuid().ToString("N"), name, passwordHash, quota.Id, true, now, []);
            try { Commit([.. _accounts, account]); }
            catch
            {
                // A crash can leave an unbound zero quota; a normal failure is compensated.
                try { _ledger.DiscardUnusedRegistration(quota.Id); } catch { }
                throw;
            }
            return new(account.Id, account.Revision);
        }
    }
    public (string Username, TokenInfo Quota) Profile(DesktopAccountIdentity identity)
    {
        lock (_gate)
        {
            var account = _accounts.SingleOrDefault(a => a.Id == identity.Id && a.Revision == identity.Revision && a.Enabled);
            if (account?.TokenId is not { } id) throw Unauthorized();
            ValidateSpace(account);
            try { return (account.DisplayName ?? account.Username, _ledger.Inspect(_ledger.AccessById(id))); }
            catch (GatewayFailure) { throw Unauthorized(); }
        }
    }
    public AccountInfo Update(string id, AccountUpdate input)
    {
        if (input.Password is not null) AccountProtocol.Password(input.Password);
        if (input.Password is null && input.Enabled is null && input.Administrator is null && input.TokenId is null) throw new ArgumentException("没有可更新的账号字段。");
        lock (_gate)
        {
            var index = Array.FindIndex(_accounts, account => account.Id == id);
            if (index < 0) throw new GatewayFailure(404, "account_missing", "账号不存在。");
            var previous = _accounts[index]; var next = _accounts.ToArray();
            if (previous.SpaceSubject is not null && (input.Password is not null || input.Administrator is not null))
                throw new GatewayFailure(409, "space_owned", "密码与管理员身份由Aurora空间管理。");
            if (input.TokenId is { } tokenId)
            {
                if (previous.TokenId is not null && previous.TokenId != tokenId || _accounts.Any(account => account.Id != id && account.TokenId == tokenId))
                    throw new GatewayFailure(409, "quota_assigned", "账号已有额度，或所选额度已关联其他账号。");
                RequireQuota(tokenId);
            }
            if (previous.Enabled && previous.Administrator && (input.Enabled == false || input.Administrator == false) &&
                !_accounts.Any(account => account.Id != id && account.Enabled && account.Administrator))
                throw new GatewayFailure(409, "last_administrator", "请保留至少一位启用的管理员。");
            if (input.Administrator == false && (input.TokenId ?? previous.TokenId) is null) throw new ArgumentException("此账号没有桌面额度，不能改为仅客户端账号。");
            var invalidate = input.Password is not null || input.Enabled == false || input.Administrator is not null && input.Administrator != previous.Administrator;
            next[index] = previous with { PasswordHash = input.Password is null ? previous.PasswordHash : _hasher.HashPassword(this, input.Password),
                Enabled = input.Enabled ?? previous.Enabled, Administrator = input.Administrator ?? previous.Administrator, TokenId = input.TokenId ?? previous.TokenId,
                Sessions = invalidate ? [] : previous.Sessions, Revision = invalidate ? checked(previous.Revision + 1) : previous.Revision,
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
    private (int Index, PasswordVerificationResult Result) Authenticate(AccountLoginRequest input, string source, bool administrator)
    {
        var name = AccountProtocol.Username(input.Username); AccountProtocol.Password(input.Password);
        lock (_gate)
        {
            Limit(source); var now = _clock.GetUtcNow(); var index = Array.FindIndex(_accounts, account => account.Username == name);
            var account = index < 0 ? null : _accounts[index];
            if (account?.SpaceSubject is not null) throw Unauthorized();
            if (account?.LockedUntil > now) throw new GatewayFailure(429, "account_locked", "登录尝试过多，请稍后重试。");
            var result = _hasher.VerifyHashedPassword(this, account?.PasswordHash ?? _dummyHash, input.Password);
            if (account is null || !account.Enabled || administrator && !account.Administrator || result == PasswordVerificationResult.Failed)
            {
                if (account is { Enabled: true })
                {
                    var failures = account.LockedUntil <= now ? 1 : Math.Min(5, account.Failures + 1);
                    var next = _accounts.ToArray(); next[index] = account with { Failures = failures, LockedUntil = failures >= 5 ? now.AddMinutes(5) : null };
                    Commit(next);
                }
                throw Unauthorized();
            }
            return (index, result);
        }
    }
    public AdministratorIdentity AuthenticateAdministrator(AccountLoginRequest input, string source)
    {
        lock (_gate)
        {
            var (index, result) = Authenticate(input, source, true); var account = _accounts[index];
            var next = _accounts.ToArray(); next[index] = account with { Failures = 0, LockedUntil = null,
                PasswordHash = result == PasswordVerificationResult.SuccessRehashNeeded ? _hasher.HashPassword(this, input.Password) : account.PasswordHash };
            Commit(next); return Identity(next[index]);
        }
    }
    // Shared credential verification for a portal binding; no quota or role is granted here.
    public AdministratorIdentity AuthenticatePortal(AccountLoginRequest input, string source)
    {
        lock (_gate)
        {
            var (index, result) = Authenticate(input, source, false); var account = _accounts[index];
            var next = _accounts.ToArray(); next[index] = account with { Failures = 0, LockedUntil = null,
                PasswordHash = result == PasswordVerificationResult.SuccessRehashNeeded ? _hasher.HashPassword(this, input.Password) : account.PasswordHash };
            Commit(next); return Identity(next[index]);
        }
    }
    public bool PortalIdentityValid(AdministratorIdentity identity)
    { lock (_gate) { var account = _accounts.SingleOrDefault(a => a.Id == identity.Id && a.Enabled && a.Revision == identity.Revision); if (account is null) return false; ValidateSpace(account); return true; } }
    public AccountLoginReply Login(AccountLoginRequest input, string source)
    { lock (_gate) return IssueSession(AuthenticateDesktop(input, source)); }
    public DesktopAccountIdentity AuthenticateDesktop(AccountLoginRequest input, string source)
    {
        lock (_gate)
        {
            var (index, result) = Authenticate(input, source, false); var account = _accounts[index];
            try { _ = account.TokenId is { } id ? _ledger.AccessById(id) : throw Unauthorized(); } catch (GatewayFailure) { throw Unauthorized(); }
            var next = _accounts.ToArray(); next[index] = account with { Failures = 0, LockedUntil = null,
                PasswordHash = result == PasswordVerificationResult.SuccessRehashNeeded ? _hasher.HashPassword(this, input.Password) : account.PasswordHash };
            Commit(next); return new(account.Id, account.Revision);
        }
    }
    public AccountLoginReply IssueSession(DesktopAccountIdentity identity)
    {
        lock (_gate)
        {
            var index = Array.FindIndex(_accounts, account => account.Id == identity.Id && account.Revision == identity.Revision && account.Enabled);
            if (index < 0) throw Unauthorized();
            var account = _accounts[index]; var now = _clock.GetUtcNow();
            ValidateSpace(account);
            LedgerAccess access;
            try { access = account.TokenId is { } id ? _ledger.AccessById(id) : throw Unauthorized(); } catch (GatewayFailure) { throw Unauthorized(); }
            var raw = AccountProtocol.SessionPrefix + TokenLedger.Secret();
            var expiry = new[] { now.AddDays(30), _ledger.Inspect(access).ExpiresAt }.Min();
            var updated = account with { Sessions = [.. account.Sessions.Where(session => session.ExpiresAt > now).OrderBy(session => session.ExpiresAt).TakeLast(4), new(Hash(raw), expiry)],
                Failures = 0, LockedUntil = null };
            var values = _accounts.ToArray(); values[index] = updated; Commit(values);
            return new(raw, account.DisplayName ?? account.Username, expiry, _ledger.Inspect(access));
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
            if (account?.TokenId is not { } id) throw Unauthorized();
            ValidateSpace(account);
            _ = _ledger.AccessById(id);
            return new(id, "account");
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
    // Only accepts an already authenticated account/API-key access. Quotas are
    // uniquely assigned to accounts; raw legacy quota tokens cannot claim identity.
    internal string SpaceSubjectFor(LedgerAccess access)
    {
        if (access.CredentialKind is not ("account" or "api_key")) throw Unauthorized();
        lock (_gate)
        {
            var account = _accounts.SingleOrDefault(a => a.Enabled && a.TokenId == access.Id);
            if (account?.SpaceSubject is not { } subject) throw Unauthorized();
            ValidateSpace(account);
            return subject;
        }
    }
    public void VerifyRecoveryPassword(string credential, string password, string source)
    {
        if (!AccountProtocol.IsSession(credential)) throw Unauthorized();
        if (password.Length is < 1 or > 128) throw Unauthorized();
        lock (_gate)
        {
            var hash = Hash(credential); var now = _clock.GetUtcNow();
            var account = _accounts.SingleOrDefault(a => a.Enabled && a.Sessions.Any(s => s.ExpiresAt > now &&
                CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(s.Hash), Encoding.ASCII.GetBytes(hash))));
            if (account is null) throw Unauthorized();
            // Resolve also checks current quota validity. Reuse lockout/rate limits and
            // password verification, without minting or evicting any desktop session.
            _ = Resolve(credential);
            if (account.SpaceSubject is { } subject)
            {
                Limit(source);
                var current = (_space ?? throw Unauthorized()).Read(subject, password);
                if (current.Version != account.SpaceVersion) throw Unauthorized();
                return;
            }
            var identity = AuthenticateDesktop(new(account.Username, password), source);
            if (identity.Id != account.Id || identity.Revision != account.Revision) throw Unauthorized();
        }
    }
    private void Commit(Account[] next, Dictionary<string, long>? revocations = null, long? ownerVersion = null, string? owner = null)
    {
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                JsonSerializer.Serialize(output, new Document(1, next, revocations ?? _spaceRevocations,
                    ownerVersion ?? _spaceOwnerVersion, ownerVersion.HasValue ? owner : _spaceOwner), JsonData.Options); output.Flush(true);
            }
            File.Move(temporary, _path, true); _accounts = next;
            if (revocations is not null) _spaceRevocations = revocations;
            if (ownerVersion.HasValue) { _spaceOwnerVersion = ownerVersion.Value; _spaceOwner = owner; }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
