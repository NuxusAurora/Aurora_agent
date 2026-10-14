using System.IO;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Local, durable user facts. No dependency on UI, tools, provider or desktop state.
internal sealed class UserMemoryStore
{
    private readonly ConversationFile<UserMemoryEntry[]> _file;
    private readonly Func<UserMemoryEntry[], bool> _save;
    private readonly object _gate = new();
    private UserMemoryEntry[] _entries;
    public string Warning => _file.Warning;
    public UserMemoryStore(string dataRoot, Func<UserMemoryEntry[], bool>? save = null)
    {
        _file = new(Path.Combine(dataRoot, "memory", "user-memory.json"), "用户记忆", long.MaxValue,
            entries => entries.All(entry => entry is not null && Guid.TryParseExact(entry.Id, "N", out _) &&
                entry.Kind is "instruction" or "preference" && UserMemory.IsSafeText(entry.Text)) &&
                entries.Select(entry => entry.Id).Distinct().Count() == entries.Length);
        _entries = _file.Load([]);
        _save = save ?? _file.TrySave;
    }
    public UserMemoryEntry[] Snapshot() { lock (_gate) return [.. _entries]; }
    public void Apply(string userRequest, UserMemoryChange[]? changes)
    {
        if (changes is not { Length: > 0 }) return;
        lock (_gate)
        {
            if (Warning.Contains("无法恢复", StringComparison.Ordinal)) throw new IOException(Warning + "未覆盖原记忆库。");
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
