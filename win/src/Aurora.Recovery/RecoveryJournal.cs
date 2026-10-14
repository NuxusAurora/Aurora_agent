using System.Security.Cryptography;
using System.Text.Json;

namespace Aurora.Recovery;

public interface IRecoveryCodec
{
    byte[] Protect(byte[] bytes);
    byte[] Unprotect(byte[] bytes);
}
public interface IRecoveryTarget
{
    byte[]? Read(string target);
    void Restore(string target, byte[]? snapshot);
}
public sealed record RecoveryItem(string Label, string Target, string Outcome);
public sealed record RecoveryReport(int Restored, RecoveryItem[] Remaining);
public sealed record RecoverySummary(int Recoverable, int Unconfirmed, int Irreversible, DateTimeOffset? StartedAt);
public sealed record RecoveryChoice(string Target, string Label, int Records, int Unconfirmed, bool CanRestore);
public sealed class RecoveryAuthenticationException(string message, Exception inner) : InvalidOperationException(message, inner);

// Trusted composition supplies account verification and platform adapters.
// The journal owns authentication-before-replay, snapshots, ordering and durable progress.
public sealed class RecoveryJournal : IDisposable
{
    private sealed record Entry(string Id, DateTimeOffset At, string Target, string Label,
        byte[]? Before, byte[]? After, bool Confirmed, bool Restored, bool Irreversible);
    private sealed record Document(int Version, Entry[] Entries);
    private readonly string _path;
    private readonly IRecoveryCodec _codec;
    private readonly Func<string, CancellationToken, Task> _authenticate;
    private readonly Dictionary<string, IRecoveryTarget> _targets = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private readonly SemaphoreSlim _replay = new(1);
    private readonly FileStream _lease;
    private Entry[] _entries;
    private bool _restoring, _disposed;
    private const int MaximumDocument = 256 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    public RecoveryJournal(string directory, IRecoveryCodec codec, Func<string, CancellationToken, Task> authenticate)
    {
        directory = Path.GetFullPath(directory); CheckLinks(directory); Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "journal.bin"); _codec = codec; _authenticate = authenticate;
        CheckLinks(Path.Combine(directory, "journal.lock"));
        _lease = new FileStream(Path.Combine(directory, "journal.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (!File.Exists(_path)) { _entries = []; if (File.Exists(_path + ".bak")) throw new InvalidDataException("恢复日志缺失但备份仍在，拒绝建立空日志。"); }
            else
            {
                CheckLinks(_path);
                if (new FileInfo(_path).Length > MaximumDocument) throw new InvalidDataException("恢复日志过大。");
                var bytes = codec.Unprotect(File.ReadAllBytes(_path));
                try
                {
                    var data = JsonSerializer.Deserialize<Document>(bytes, Json);
                    if (data is not { Version: 1, Entries.Length: <= 10000 } || data.Entries.Any(e => e is null ||
                        !Guid.TryParseExact(e.Id, "N", out _) || string.IsNullOrWhiteSpace(e.Target) || e.Target.Length > 32768 || e.Label is null || e.Label.Length > 512 ||
                        e.Before?.Length > 32 * 1024 * 1024 || e.After?.Length > 32 * 1024 * 1024) || data.Entries.Select(e => e.Id).Distinct().Count() != data.Entries.Length)
                        throw new InvalidDataException("恢复日志无效，原始文件已保留。");
                    _entries = data.Entries;
                }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }
            _targets.Add("file", new Files());
        }
        catch { _lease.Dispose(); throw; }
    }
    public void Register(string kind, IRecoveryTarget target)
    {
        lock (_gate) { Available(); if (kind is "file" or "opaque" || kind.Contains(':')) throw new ArgumentException("恢复适配器身份无效。"); _targets.Add(kind, target); }
    }
    public RecoverySummary Summary
    {
        get
        {
            lock (_gate)
            {
                var active = _entries.Where(e => !e.Restored).ToArray();
                return new(active.Count(e => !e.Irreversible && e.Confirmed), active.Count(e => !e.Irreversible && !e.Confirmed),
                    active.Count(e => e.Irreversible), active.FirstOrDefault()?.At);
            }
        }
    }
    public void RecordIrreversible(string label)
    {
        lock (_gate) { Available(); Add(new(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, "opaque:" + Guid.NewGuid().ToString("N"), Label(label), null, null, true, false, true)); }
    }
    public RecoveryChoice[] Choices
    {
        get
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                // Metadata only; never read targets or expose snapshots to the caller.
                return _entries.Reverse().Where(e => !e.Restored)
                    .GroupBy(e => e.Target, StringComparer.OrdinalIgnoreCase)
                    .Select(group => new RecoveryChoice(group.Key, group.First().Label, group.Count(),
                        group.Count(e => !e.Confirmed), group.All(e => !e.Irreversible))).ToArray();
            }
        }
    }
    public string Begin(string target, string label, byte[]? expectedAfter = null, bool knownAfter = false)
    {
        lock (_gate)
        {
            Available(); var adapter = Adapter(target); var before = adapter.Read(target);
            if (before?.Length > 32 * 1024 * 1024 || expectedAfter?.Length > 32 * 1024 * 1024) throw new IOException("恢复快照超过32MiB，修改已阻止。");
            var id = Guid.NewGuid().ToString("N");
            Add(new(id, DateTimeOffset.UtcNow, target, Label(label), before?.ToArray(), expectedAfter?.ToArray(), knownAfter, false, false));
            return id;
        }
    }
    public void Complete(string id)
    {
        lock (_gate)
        {
            Available(); var index = Array.FindIndex(_entries, e => e.Id == id);
            if (index < 0) throw new ArgumentException("恢复记录不存在。");
            var entry = _entries[index]; var after = Adapter(entry.Target).Read(entry.Target);
            var next = _entries.ToArray(); next[index] = entry with { After = after?.ToArray(), Confirmed = true, Restored = Same(entry.Before, after) };
            Save(next); _entries = next;
        }
    }
    public void FileChange(string path, string label, byte[]? expectedAfter, Action change)
    {
        lock (_gate)
        {
            var id = Begin(FileTarget(path), label, expectedAfter, true);
            // Intended state was saved first, so failed/cancelled writes stay safely recoverable.
            change(); Complete(id);
        }
    }
    public static string FileTarget(string path) => "file:" + Path.GetFullPath(path);
    public Task<RecoveryReport> RestoreAllAsync(string password, CancellationToken cancellation) => RestoreAsync(password, null, cancellation);
    public Task<RecoveryReport> RestoreSelectedAsync(string password, IReadOnlyCollection<string> targets, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(targets);
        var selected = new HashSet<string>(targets, StringComparer.OrdinalIgnoreCase);
        if (selected.Count == 0 || selected.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("请选择有效的恢复目标。", nameof(targets));
        return RestoreAsync(password, selected, cancellation);
    }
    private async Task<RecoveryReport> RestoreAsync(string password, HashSet<string>? selected, CancellationToken cancellation)
    {
        await _replay.WaitAsync(cancellation);
        try
        {
            lock (_gate)
            {
                Available();
                if (selected is not null && selected.Any(target => !_entries.Any(e => !e.Restored && !e.Irreversible && selected.Comparer.Equals(e.Target, target))))
                    throw new ArgumentException("恢复目标已失效，请重新打开恢复窗口。", nameof(selected));
                _restoring = true;
            }
            // No target access or mutation before current-account password verification succeeds.
            try { await _authenticate(password, cancellation); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { throw new RecoveryAuthenticationException(error.Message, error); }
            cancellation.ThrowIfCancellationRequested();
            var results = new List<RecoveryItem>(); var blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var count = 0;
            Entry[] entries; lock (_gate) entries = _entries.ToArray();
            foreach (var entry in entries.Reverse().Where(e => !e.Restored))
            {
                cancellation.ThrowIfCancellationRequested();
                if (entry.Irreversible) { results.Add(new(entry.Label, "外部操作", "无法保证撤销；操作可能已执行")); continue; }
                // A selection covers the complete active history of each target.
                // Unselected targets are never read, written or marked restored.
                if (selected is not null && !selected.Contains(entry.Target)) continue;
                if (blocked.Contains(entry.Target)) { results.Add(new(entry.Label, entry.Target, "该目标有较新的冲突或失败，保留早期记录")); continue; }
                try
                {
                    var adapter = Adapter(entry.Target); var actual = adapter.Read(entry.Target);
                    if (!Same(actual, entry.Before))
                    {
                        if (!entry.Confirmed || !Same(actual, entry.After))
                        { blocked.Add(entry.Target); results.Add(new(entry.Label, entry.Target, entry.Confirmed ? "目标已被再次修改，保留当前内容" : "操作结果未确认，保留当前内容")); continue; }
                        cancellation.ThrowIfCancellationRequested();
                        adapter.Restore(entry.Target, entry.Before?.ToArray());
                        if (!Same(adapter.Read(entry.Target), entry.Before)) throw new IOException("恢复后读回不一致");
                    }
                    lock (_gate)
                    {
                        var next = _entries.Select(e => e.Id == entry.Id ? e with { Restored = true } : e).ToArray(); Save(next); _entries = next;
                    }
                    count++;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
                { blocked.Add(entry.Target); results.Add(new(entry.Label, entry.Target, "未恢复：" + error.Message)); }
            }
            return new(count, [.. results]);
        }
        finally { lock (_gate) _restoring = false; _replay.Release(); }
    }
    private IRecoveryTarget Adapter(string target)
    {
        var separator = target.IndexOf(':');
        if (separator < 1 || !_targets.TryGetValue(target[..separator], out var adapter)) throw new InvalidOperationException("恢复适配器不可用：" + target);
        if (target.StartsWith("file:", StringComparison.Ordinal) && Inside(target[5..], Path.GetDirectoryName(_path)!))
            throw new UnauthorizedAccessException("恢复记录不能操作自己的日志或备份。");
        return adapter;
    }
    private void Add(Entry entry) { var next = _entries.Append(entry).ToArray(); Save(next); _entries = next; }
    private void Save(Entry[] entries)
    {
        if (entries.Length > 10000) throw new IOException("恢复记录已达上限，请先完成恢复或联系维护；不自动删除备份。");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(1, entries), Json);
        try
        {
            if (bytes.Length > MaximumDocument - 65536) throw new IOException("恢复日志已达容量上限，修改已阻止。");
            var encrypted = _codec.Protect(bytes); CheckLinks(_path); CheckLinks(_path + ".bak");
            AtomicWrite(_path, encrypted, backup: true);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    private void Available() { ObjectDisposedException.ThrowIf(_disposed, this); if (_restoring) throw new InvalidOperationException("正在恢复，暂不能执行新的修改。"); }
    private static string Label(string label) => label[..Math.Min(label.Length, 512)];
    private static bool Same(byte[]? first, byte[]? second) => first is null ? second is null : second is not null && first.AsSpan().SequenceEqual(second);
    private static bool Inside(string path, string root) => Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Path.GetFullPath(path).Equals(root, StringComparison.OrdinalIgnoreCase);
    public static void CheckLinks(string path)
    {
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new UnauthorizedAccessException("恢复功能不跟随符号链接或目录联接。");
    }
    private static void AtomicWrite(string path, byte[] bytes, bool backup = false)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            CheckLinks(path);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { stream.Write(bytes); stream.Flush(true); }
            CheckLinks(path);
            if (File.Exists(path)) File.Replace(temporary, path, backup ? path + ".bak" : null); else File.Move(temporary, path, false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private sealed class Files : IRecoveryTarget
    {
        private static string PathOf(string target) => Path.GetFullPath(target[5..]);
        public byte[]? Read(string target)
        {
            var path = PathOf(target); CheckLinks(path);
            if (Directory.Exists(path)) throw new IOException("文件目标变成了目录");
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > 32 * 1024 * 1024) throw new IOException("恢复文件超过32MiB");
            var bytes = new byte[stream.Length]; stream.ReadExactly(bytes); return bytes;
        }
        public void Restore(string target, byte[]? snapshot)
        {
            var path = PathOf(target); CheckLinks(path);
            if (snapshot is null) { File.Delete(path); return; }
            if (!Directory.Exists(Path.GetDirectoryName(path))) throw new IOException("原文件目录不存在，未自动创建");
            AtomicWrite(path, snapshot);
        }
    }
    public void Dispose() { lock (_gate) { if (_restoring) throw new InvalidOperationException("恢复结束前不能释放日志。"); if (_disposed) return; _disposed = true; _lease.Dispose(); } }
}
