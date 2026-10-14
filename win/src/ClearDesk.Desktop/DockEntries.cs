using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal sealed record DockEntry(string Id, string Name, string Target);
internal sealed record DockEntryFile(int Version, DockEntry[] Entries);

// Explicit desktop drops or confirmed observed recent apps add targets. Paths stay local.
internal sealed class DockEntries
{
    private readonly string _path;
    private readonly string[] _roots;
    private DockEntry[] _entries = [];
    private readonly Aurora.Recovery.RecoveryJournal? _recovery;
    private readonly DesktopSettingsRecovery? _settingsRecovery;
    internal DockEntry[] Snapshot => [.. _entries];
    internal DockEntries(string dataRoot, string[]? desktopRoots = null, Aurora.Recovery.RecoveryJournal? recovery = null, DesktopSettingsRecovery? settingsRecovery = null)
    {
        _path = Path.Combine(dataRoot, "dock-entries.json");
        _recovery = recovery;
        _settingsRecovery = settingsRecovery;
        _roots = (desktopRoots ?? [Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)]).Where(root => !string.IsNullOrEmpty(root)).Select(Path.GetFullPath).ToArray();
        if (!File.Exists(_path)) return;
        if (new FileInfo(_path).Length > 1_048_576) throw new InvalidDataException("底栏入口配置过大。");
        var stored = JsonSerializer.Deserialize<DockEntryFile>(File.ReadAllBytes(_path), JsonData.Options);
        if (stored is null || stored.Version != 1 || stored.Entries is null || stored.Entries.Length > 200) throw new InvalidDataException("底栏入口配置不可用。");
        _entries = stored.Entries.Select(entry => Validate(entry)).ToArray();
        if (_entries.Select(entry => entry.Id).Distinct().Count() != _entries.Length) throw new InvalidDataException("底栏入口身份重复。");
    }
    internal bool Contains(string id) => DockSettings.AllowedItems.Contains(id) || _entries.Any(entry => entry.Id == id);
    internal string[] Ids() => [.. DockSettings.AllowedItems, .. _entries.Select(entry => entry.Id)];
    internal object[] Describe() => _entries.Select(entry => (object)new { entry.Id, entry.Name }).ToArray();
    internal DockEntry Resolve(string id) => _entries.FirstOrDefault(entry => entry.Id == id) ?? throw new ArgumentException("这个底栏入口没有登记，请从桌面重新拖入。");
    internal string[] Register(string[] targets)
    {
        if (targets.Length is < 1 or > 12) throw new ArgumentException("一次可以拖入 1–12 个桌面入口。");
        var next = _entries.ToList(); var ids = new List<string>();
        foreach (var target in targets)
        {
            var normalized = Normalize(target, true);
            var id = Identity(normalized);
            var name = DockDropData.ShellName(normalized) ?? (Path.GetExtension(normalized).ToLowerInvariant() is ".lnk" or ".url" ? Path.GetFileNameWithoutExtension(normalized) : Path.GetFileName(normalized));
            name = new string(name.Where(character => !char.IsControl(character)).Take(80).ToArray());
            if (name.Length == 0) name = "桌面入口";
            if (next.All(entry => entry.Id != id)) next.Add(new(id, name, normalized));
            if (!ids.Contains(id)) ids.Add(id);
        }
        if (next.Count > 200) throw new ArgumentException("已登记的桌面入口太多，请先整理配置。");
        Restore([.. next]); return [.. ids];
    }
    internal void Restore(DockEntry[] entries)
    {
        var next = entries.Select(entry => Validate(entry)).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new DockEntryFile(1, next), JsonData.Options);
        _ = _settingsRecovery?.Begin(_path, "底栏入口及顺序", bytes) ?? _recovery?.Begin(Aurora.Recovery.RecoveryJournal.FileTarget(_path), "底栏入口及顺序", bytes, true);
        try { File.WriteAllBytes(temporary, bytes); File.Move(temporary, _path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        _entries = [.. next];
    }
    internal string[] RegisterRecent(RecentApplication[] apps)
    {
        if (apps.Length is < 1 or > 8) throw new ArgumentException("近期软件数量无效。");
        var next = _entries.ToList(); var ids = new List<string>();
        foreach (var app in apps)
        {
            var target = RecentApplications.Resolve(app.Target, app.LastUsed) ?? throw new ArgumentException("近期软件入口已失效。");
            if (!target.Application.Equals(app.Application, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("确认后近期软件目标发生变化。");
            var id = RecentIdentity(target.Target);
            if (next.All(entry => entry.Id != id)) next.Add(new(id, app.Name, target.Target));
            ids.Add(id);
        }
        if (next.Count > 200) throw new ArgumentException("已登记入口超过200个。");
        Restore([.. next]); return [.. ids];
    }
    internal string LaunchTarget(string id) => id.StartsWith("recent-", StringComparison.Ordinal) ? RecentApplications.ValidateTarget(Resolve(id).Target, true) : Normalize(Resolve(id).Target, true);
    private DockEntry Validate(DockEntry entry)
    {
        if (entry is null || string.IsNullOrWhiteSpace(entry.Name) || entry.Name.Length > 80 || entry.Name.Any(char.IsControl)) throw new InvalidDataException("底栏入口名称不可用。");
        var recent = entry.Id.StartsWith("recent-", StringComparison.Ordinal);
        var target = recent ? RecentApplications.ValidateTarget(entry.Target, false) : Normalize(entry.Target, false);
        if (entry.Id != (recent ? RecentIdentity(target) : Identity(target))) throw new InvalidDataException("底栏入口身份不可用。");
        return entry with { Target = target };
    }
    private string Normalize(string target, bool requireExists)
    {
        if (DockDropData.ShellName(target) is not null) return DockDropData.NormalizeShell(target);
        if (string.IsNullOrWhiteSpace(target) || !Path.IsPathFullyQualified(target) || target.StartsWith(@"\\", StringComparison.Ordinal) || target.Any(char.IsControl)) throw new ArgumentException("请拖入本机桌面上的入口。");
        var path = Path.GetFullPath(target);
        if (!_roots.Any(root => string.Equals(Path.GetDirectoryName(path), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("只能固定你从桌面拖入的入口。");
        if (requireExists)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) throw new FileNotFoundException("入口对应的文件已经移动或删除，请重新拖入。");
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("暂不支持桌面链接目录，请拖入普通快捷方式。");
        }
        return path;
    }
    private static string Identity(string target) => "desktop-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(target.ToUpperInvariant())))[..16].ToLowerInvariant();
    internal static string RecentIdentity(string target) => "recent-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(target.ToUpperInvariant())))[..16].ToLowerInvariant();
}

internal interface IDockLauncher { string Open(string id); }
internal sealed class DockLauncher(DockEntries entries) : IDockLauncher
{
    public string Open(string id)
    {
        if (id == "bilibili") { using var browser = Process.Start(new ProcessStartInfo(Actions.ValidateUrl("https://www.bilibili.com/").AbsoluteUri) { UseShellExecute = true }); return "已发送打开 B 站的请求。"; }
        if (Actions.Apps.Contains(id)) { AppCatalog.Start(id); return "已发送打开软件的请求。"; }
        var target = entries.LaunchTarget(id);
        var start = DockDropData.ShellName(target) is null
            ? new ProcessStartInfo(target) { UseShellExecute = true }
            : new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = true, ArgumentList = { target } };
        using var process = Process.Start(start);
        return "已发送打开桌面入口的请求。";
    }
}
