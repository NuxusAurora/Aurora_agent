using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public sealed class GatewayFailure(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}
public sealed record Reservation(string TokenId, string Id, long Amount, string CredentialKind = "unknown", string? ApiKeyId = null, string? ApiKeyName = null);
// Only an authenticated legacy token or the account service can create this identity.
public sealed class LedgerAccess
{
    internal string Id { get; }
    internal string CredentialKind { get; }
    internal string? ApiKeyId { get; }
    internal string? ApiKeyName { get; }
    internal LedgerAccess(string id, string credentialKind = "legacy", string? apiKeyId = null, string? apiKeyName = null)
    { Id = id; CredentialKind = credentialKind; ApiKeyId = apiKeyId; ApiKeyName = apiKeyName; }
}
public sealed record UsageDetails(string Variant, string Model, string Outcome, long? InputTokens, long? OutputTokens);
public sealed record QuotaUpdate(long TokenLimit);
public sealed record ReminderUpdate([property: System.Text.Json.Serialization.JsonRequired] long ReminderThreshold);
public sealed record UsageEvent(string Id, DateTimeOffset At, string TokenId, string Variant, string Model,
    string Outcome, long? InputTokens, long? OutputTokens, long ChargedTokens, bool Estimated,
    string CredentialKind = "unknown", string? ApiKeyId = null, string? ApiKeyName = null);

// One process owns the ledger. Every mutation is durable before it becomes observable.
public sealed partial class TokenLedger : IDisposable
{
    private sealed record Entry(string Id, string Label, string Hash, DateTimeOffset ExpiresAt,
        string[] Variants, long TokenLimit, long UsedTokens, Dictionary<string, long> Reservations, bool Revoked, UsageEvent[]? Usage = null, long ReminderThreshold = 10000,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ForeignOperation[]? ForeignOperations = null);
    private readonly string _path;
    private readonly FileStream _lease;
    private readonly object _gate = new();
    private readonly TimeProvider _clock;
    private readonly Dictionary<string, Queue<DateTimeOffset>> _recent = [];
    private Entry[] _entries;
    public TokenLedger(string directory, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "tokens.json");
        _lease = new FileStream(Path.Combine(directory, "ledger.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (File.Exists(_path) && new FileInfo(_path).Length > 4_194_304) throw new InvalidDataException("令牌账本过大。");
            _entries = File.Exists(_path) ? JsonSerializer.Deserialize<Entry[]>(File.ReadAllBytes(_path), JsonData.Options)
                ?? throw new InvalidDataException("令牌账本为空。") : [];
            if (_entries.Length > 1000 || _entries.Any(e => e is null || e.Id is not { Length: 32 } || e.Hash is not { Length: 64 } ||
                e.Label is not { Length: >= 1 and <= 80 } || e.TokenLimit < 0 || e.UsedTokens < 0 || e.ReminderThreshold is < 0 or > 1_000_000_000_000 ||
                e.Variants is not { Length: >= 1 and <= 2 } || e.Variants.Any(v => v is not ("light" or "pro")) ||
                e.Reservations is null || e.Reservations.Values.Any(v => v <= 0) || !ValidForeign(e)) ||
                _entries.Select(e => e.Id).Distinct().Count() != _entries.Length || _entries.Select(e => e.Hash).Distinct().Count() != _entries.Length ||
                _entries.Sum(e => e.ForeignOperations?.Length ?? 0) > 1000 ||
                _entries.SelectMany(e => e.ForeignOperations ?? []).Select(o => o.Reservation.Id).Distinct().Count() != _entries.Sum(e => e.ForeignOperations?.Length ?? 0))
                throw new InvalidDataException("令牌账本内容无效，拒绝重置额度。");
            // A prior process may have died after the upstream accepted a request.
            // Charge its conservative reservation; never replay or silently refund it.
            if (_entries.Any(e => e.Reservations.Count != 0)) Commit(_entries.Select(e => e with
                { UsedTokens = checked(e.UsedTokens + e.Reservations.Values.Sum()), Reservations = [],
                    ForeignOperations = e.ForeignOperations?.Select(o => o.Status == "pending" ? o with { Status = "interrupted", ChargedTokens = o.Reservation.Amount } : o).ToArray(),
                    Usage = [.. e.Usage ?? [], .. e.Reservations.Select(r => new UsageEvent(r.Key, _clock.GetUtcNow(), e.Id,
                        "unknown", "unknown", "interrupted", null, null, r.Value, true))] }).ToArray());
        }
        catch { _lease.Dispose(); throw; }
    }
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public static string Secret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static TokenInfo Info(Entry e) => new(e.Id, e.Label, e.ExpiresAt, e.Variants.ToArray(), e.TokenLimit, e.UsedTokens, e.Reservations.Values.Sum(), e.Revoked, e.ReminderThreshold);
    public TokenInfo UpdateReminder(LedgerAccess access, long threshold)
    {
        if (threshold is < 0 or > 1_000_000_000_000) throw new GatewayFailure(400, "invalid_reminder", "提醒数额需为0至1000000000000的整数。");
        lock (_gate)
        {
            var index = FindId(access.Id); var next = _entries.ToArray();
            next[index] = next[index] with { ReminderThreshold = threshold }; Commit(next); return Info(next[index]);
        }
    }
    public IssuedToken Issue(IssueTokenRequest request)
    {
        if (request.Label is not { Length: >= 1 and <= 80 } || string.IsNullOrWhiteSpace(request.Label) ||
            request.TokenLimit is < 0 or > 1_000_000_000_000 || request.ValidDays is < 1 or > 365 ||
            request.Variants is not { Length: >= 1 and <= 2 } || request.Variants.Any(v => v is not ("light" or "pro")) ||
            request.Variants.Distinct().Count() != request.Variants.Length)
            throw new GatewayFailure(400, "invalid_token", "令牌名称、额度、有效期或档位无效。");
        lock (_gate)
        {
            if (_entries.Length >= 1000) throw new GatewayFailure(409, "token_limit", "自用账本最多保存1000个令牌。");
            var token = "aurora_" + Secret();
            var entry = new Entry(Guid.NewGuid().ToString("N"), request.Label.Trim(), Hash(token),
                _clock.GetUtcNow().AddDays(request.ValidDays), request.Variants.ToArray(), request.TokenLimit, 0, [], false);
            Commit([.. _entries, entry]);
            return new(token, Info(entry));
        }
    }
    public TokenInfo[] List() { lock (_gate) return _entries.Select(Info).ToArray(); }
    internal TokenInfo RegistrationQuota(string username) => Issue(new("账号 " + username, 0, 365, ["light", "pro"])).Info;
    // Only compensates a failed registration before its account is published.
    internal void DiscardUnusedRegistration(string id)
    {
        lock (_gate)
        {
            var entry = _entries.Single(e => e.Id == id);
            if (entry.TokenLimit != 0 || entry.UsedTokens != 0 || entry.Reservations.Count != 0 || entry.Usage is { Length: > 0 })
                throw new InvalidOperationException("不能移除已使用额度。");
            Commit(_entries.Where(e => e.Id != id).ToArray());
        }
    }
    public TokenInfo UpdateLimit(string id, long tokenLimit)
    {
        if (tokenLimit is < 0 or > 1_000_000_000_000) throw new GatewayFailure(400, "invalid_quota", "额度需为0至1000000000000的整数。");
        lock (_gate)
        {
            var index = FindId(id); var entry = _entries[index];
            if (tokenLimit < checked(entry.UsedTokens + entry.Reservations.Values.Sum()))
                throw new GatewayFailure(400, "quota_in_use", "总额度不能低于已用与正在预留的用量。");
            var next = _entries.ToArray(); next[index] = entry with { TokenLimit = tokenLimit }; Commit(next); return Info(next[index]);
        }
    }
    public UsageEvent[] Activity() { lock (_gate) return _entries.SelectMany(e => e.Usage ?? []).OrderByDescending(e => e.At).ToArray(); }
    public UsageEvent[] Activity(LedgerAccess access)
    {
        lock (_gate) return (_entries[FindId(access.Id)].Usage ?? []).OrderByDescending(e => e.At).ToArray();
    }
    private int Find(string token)
    {
        if (token.Length != 50 || !token.StartsWith("aurora_", StringComparison.Ordinal)) throw Unauthorized();
        var hash = Hash(token);
        var index = Array.FindIndex(_entries, e => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(e.Hash), Encoding.ASCII.GetBytes(hash)));
        if (index < 0 || _entries[index].Revoked || _entries[index].ExpiresAt <= _clock.GetUtcNow()) throw Unauthorized();
        return index;
    }
    private static GatewayFailure Unauthorized() => new(401, "unauthorized", "Aurora令牌无效、到期或已撤销。");
    public LedgerAccess Resolve(string token) { lock (_gate) return new(_entries[Find(token)].Id); }
    internal LedgerAccess AccessById(string id) { lock (_gate) { _ = FindId(id); return new(id); } }
    private int FindId(string id)
    {
        var index = Array.FindIndex(_entries, entry => entry.Id == id);
        if (index < 0 || _entries[index].Revoked || _entries[index].ExpiresAt <= _clock.GetUtcNow()) throw Unauthorized();
        return index;
    }
    public TokenInfo Inspect(string token) => Inspect(Resolve(token));
    public TokenInfo Inspect(LedgerAccess access) { lock (_gate) return Info(_entries[FindId(access.Id)]); }
    public void Revoke(string id)
    {
        lock (_gate)
        {
            var index = Array.FindIndex(_entries, e => e.Id == id);
            if (index < 0) throw new GatewayFailure(404, "not_found", "令牌不存在。");
            var next = _entries.ToArray(); next[index] = next[index] with { Revoked = true }; Commit(next);
        }
    }
    public Reservation Reserve(string token, string variant, long amount)
        => Reserve(Resolve(token), variant, amount);
    public Reservation Reserve(LedgerAccess access, string variant, long amount)
        => Reserve(access, variant, amount, false);
    // A positive balance admits one request; estimation is no longer a minimum quota.
    public Reservation ReserveRequest(LedgerAccess access, string variant, long estimatedMaximum)
        => Reserve(access, variant, estimatedMaximum, true);
    private Reservation Reserve(LedgerAccess access, string variant, long amount, bool admitPositiveBalance, string? foreignOperationId = null)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        lock (_gate)
        {
            var index = FindId(access.Id); var entry = _entries[index];
            if (!entry.Variants.Contains(variant)) throw new GatewayFailure(403, "variant_forbidden", "令牌没有该档位权限。");
            if (entry.Reservations.Count != 0) throw new GatewayFailure(429, "busy", "该令牌已有请求在执行。");
            var available = entry.TokenLimit - entry.UsedTokens;
            if (available <= 0) throw new GatewayFailure(402, "quota", "Token额度已用尽。");
            if (admitPositiveBalance) amount = Math.Min(amount, available);
            else if (amount > available) throw new GatewayFailure(402, "quota", "令牌剩余额度不足以覆盖本次请求的最大用量。");
            if (!_recent.TryGetValue(entry.Id, out var times)) _recent[entry.Id] = times = new();
            var now = _clock.GetUtcNow();
            while (times.TryPeek(out var time) && now - time >= TimeSpan.FromMinutes(1)) times.Dequeue();
            if (times.Count >= 30) throw new GatewayFailure(429, "rate_limit", "每个令牌每分钟最多30次请求。");
            var id = foreignOperationId ?? Guid.NewGuid().ToString("N");
            var reservation = new Reservation(entry.Id, id, amount, access.CredentialKind, access.ApiKeyId, access.ApiKeyName);
            var next = _entries.ToArray(); next[index] = entry with { Reservations = new() { [id] = amount },
                ForeignOperations = foreignOperationId is null ? entry.ForeignOperations : [.. entry.ForeignOperations ?? [], new(reservation, variant, now.AddMinutes(10))] }; Commit(next);
            times.Enqueue(now); return reservation;
        }
    }
    public void Settle(Reservation reservation, long? actualUsage, UsageDetails? details = null)
    {
        lock (_gate)
        {
            var index = Array.FindIndex(_entries, e => e.Id == reservation.TokenId);
            if (index < 0 || !_entries[index].Reservations.ContainsKey(reservation.Id)) throw new InvalidOperationException("请求预留记录不存在。");
            var entry = _entries[index]; var remaining = new Dictionary<string, long>(entry.Reservations); remaining.Remove(reservation.Id);
            var next = _entries.ToArray(); next[index] = entry with
                { Reservations = remaining, UsedTokens = checked(entry.UsedTokens + (actualUsage ?? reservation.Amount)),
                    Usage = [.. entry.Usage ?? [], new UsageEvent(reservation.Id, _clock.GetUtcNow(), entry.Id,
                        details?.Variant ?? "unknown", details?.Model ?? "unknown", details?.Outcome ?? "settled",
                        details?.InputTokens, details?.OutputTokens, actualUsage ?? reservation.Amount, actualUsage is null,
                        reservation.CredentialKind, reservation.ApiKeyId, reservation.ApiKeyName)] }; Commit(next);
        }
    }
    private void Commit(Entry[] next)
    {
        // Bounded history shares the same atomic commit as quota; older aggregate usage remains.
        var keep = next.SelectMany(e => e.Usage ?? []).OrderByDescending(e => e.At).Take(500).Select(e => e.Id).ToHashSet();
        next = next.Select(e => e with { Usage = (e.Usage ?? []).Where(u => keep.Contains(u.Id)).ToArray() }).ToArray();
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            { JsonSerializer.Serialize(file, next, JsonData.Options); file.Flush(true); }
            File.Move(temporary, _path, true); _entries = next;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public void Dispose() => _lease.Dispose();
}
