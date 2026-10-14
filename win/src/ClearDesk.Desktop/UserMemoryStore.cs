using System.IO;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Local, durable user facts. No dependency on UI, tools, provider or desktop state.
internal sealed class UserMemoryStore
{
    private readonly MarkdownFile<UserMemoryEntry[]> _file;
    private readonly Func<UserMemoryEntry[], bool> _save;
    private readonly object _gate = new();
    private UserMemoryEntry[] _entries;
    private string _migrationWarning = "";
    public string Warning => string.Join("\n", new[] { _migrationWarning, _file.Warning }.Where(value => value.Length != 0));
    public UserMemoryStore(string dataRoot, Func<UserMemoryEntry[], bool>? save = null)
    {
        _file = new(Path.Combine(dataRoot, "memory.md"), "用户记忆", MemoryMarkdown.Parse, MemoryMarkdown.Format);
        _entries = [];
        try
        {
            if (_file.Exists) _entries = _file.Load([]);
            else
            {
                var legacy = new ConversationFile<UserMemoryEntry[]>(Path.Combine(dataRoot, "memory", "user-memory.json"), "旧用户记忆", long.MaxValue, MemoryMarkdown.Valid);
                _entries = legacy.Load([]); _migrationWarning = legacy.Warning;
                if (!_migrationWarning.Contains("无法恢复", StringComparison.Ordinal) && !_file.TrySave(_entries))
                    _migrationWarning = "用户记忆迁移失败：" + _file.Warning;
            }
        }
        catch (IOException) { /* Snapshot/Apply report the preserved-file failure; construction never discards it. */ }
        _save = save ?? _file.TrySave;
    }
    public UserMemoryEntry[] Snapshot()
    {
        lock (_gate)
        {
            if (_migrationWarning.Contains("无法恢复", StringComparison.Ordinal) || _migrationWarning.Contains("迁移失败", StringComparison.Ordinal))
                throw new IOException(Warning);
            _entries = _file.Load([]);
            return [.. _entries];
        }
    }
    public void Apply(string userRequest, UserMemoryChange[]? changes)
    {
        if (changes is not { Length: > 0 }) return;
        lock (_gate)
        {
            if (Warning.Contains("无法恢复", StringComparison.Ordinal) || Warning.Contains("迁移失败", StringComparison.Ordinal)) throw new IOException(Warning + "未覆盖原记忆库。");
            UserMemory.Validate(changes, userRequest, _entries);
            var next = _entries.ToList();
            foreach (var change in changes)
            {
                var index = change.Id is null ? -1 : next.FindIndex(entry => entry.Id == change.Id);
                if (change.Operation == "delete") { next.RemoveAt(index); continue; }
                if (next.Any(entry => entry.Kind == change.Kind && entry.Text == change.Text && entry.Id != change.Id))
                { if (index >= 0) next.RemoveAt(index); continue; }
                var entry = new UserMemoryEntry(change.Id ?? Guid.NewGuid().ToString("N"), change.Kind, change.Text, DateTimeOffset.UtcNow);
                if (index >= 0) next[index] = entry; else next.Add(entry);
            }
            var snapshot = next.ToArray();
            if (!_save(snapshot)) throw new IOException("用户记忆未能安全保存。" + Warning);
            _entries = snapshot;
        }
    }
}
