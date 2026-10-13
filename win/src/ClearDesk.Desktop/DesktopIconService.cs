using System.IO;
using System.Text.Json;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal sealed record IconBackup(int Version, IconRect Monitor, IconPoint Origin, uint FolderFlags, uint ViewOptions, IconPlacement[] Items, string? LayoutSide = null, string? LayoutDensity = null);

internal sealed class DesktopIconService(string dataRoot, Func<IconRect[]> occupied, Func<IDesktopIconView>? viewFactory = null)
{
    private readonly string _backupPath = Path.Combine(dataRoot, "icon-layout-backup.json");
    private IDesktopIconView Open() => viewFactory?.Invoke() ?? ShellDesktopIcons.Open();
    public async Task<string> SetVisibleAsync(bool visible, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var view = Open();
        var before = view.ReadVisible();
        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (before != visible) view.SetVisible(visible);
            await VerifyVisibilityAsync(view, visible, cancellation);
        }
        catch (Exception error)
        {
            try
            {
                if (view.ReadVisible() != before) view.SetVisible(before);
                await VerifyVisibilityAsync(view, before, CancellationToken.None);
            }
            catch (Exception rollback)
            { throw new InvalidOperationException("桌面图标显示设置未完成，原可见性也未能恢复；请明确说显示或隐藏图标重试。", new AggregateException(error, rollback)); }
            throw;
        }
        return visible ? "已显示 Windows 桌面图标，并读回桌面视图确认。" : "已隐藏 Windows 桌面图标，并读回桌面视图确认。";
    }
    private static async Task VerifyVisibilityAsync(IDesktopIconView view, bool visible, CancellationToken cancellation)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            if (view.ReadVisible() == visible) return;
            await Task.Delay(50, cancellation);
        }
        throw new InvalidOperationException("Windows 桌面图标的实际可见性未达到要求，已尝试恢复原状态。");
    }
    public async Task<string> ArrangeAsync(string side, string? density, CancellationToken cancellation)
    {
        if (side is not ("left" or "right") || density is not (null or "normal" or "compact" or "spacious")) throw new ArgumentException("图标排列参数无效。");
        cancellation.ThrowIfCancellationRequested();
        using var view = Open();
        var before = view.Read();
        var icons = before.Icons.Where(icon => before.Monitor.Contains(icon.Position)).OrderBy(icon => icon.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(icon => icon.Identity, StringComparer.Ordinal).ToArray();
        if (icons.Length == 0) return "主屏幕上没有需要整理的桌面图标。";
        var factor = density == "compact" ? 1 : density == "spacious" ? 1.4 : 1.15;
        var cell = new IconPoint((int)Math.Ceiling(before.Spacing.X * factor), (int)Math.Ceiling(before.Spacing.Y * factor));
        var margin = Math.Max(8, (int)Math.Round(12 * before.Dpi / 96.0));
        var area = before.WorkArea;
        area = new(area.X + margin, area.Y + margin, area.Width - margin * 2, area.Height - margin * 2);
        var obstacles = occupied().Select(rect => new IconRect(rect.X - before.Origin.X - margin, rect.Y - before.Origin.Y - margin, rect.Width + margin * 2, rect.Height + margin * 2)).ToArray();
        var positions = IconGrid.Arrange(icons.Length, area, cell, side, obstacles);
        var placements = icons.Select((icon, index) => new IconPlacement(icon.Identity, positions[index])).ToArray();
        var backup = Backup(before, icons);
        var previousFile = ReadBackupBytes();
        Save(backup);
        try
        {
            cancellation.ThrowIfCancellationRequested();
            view.SetOptions(0, before.ViewOptions | 2);
            view.Position(placements);
            await VerifyAsync(view, placements, cancellation);
            Save(backup with { LayoutSide = side, LayoutDensity = density ?? "normal" });
        }
        catch (Exception error)
        {
            await RollbackAsync(view, backup, error);
            RestoreBackupFile(previousFile);
            throw;
        }
        return $"已把 {icons.Length} 个桌面图标整齐排在{(side == "right" ? "右侧" : "左侧")}，留出桌面空间；可以说“恢复图标排列”。";
    }
    public async Task<string> RestoreAsync(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var bytes = ReadBackupBytes() ?? throw new InvalidOperationException("还没有图标排列备份；先说“整理桌面图标”。");
        IconBackup backup;
        try { backup = JsonSerializer.Deserialize<IconBackup>(bytes, JsonData.Options) ?? throw new InvalidOperationException("图标排列备份不可用。"); }
        catch (JsonException error) { throw new InvalidOperationException("图标排列备份不可用，当前图标保持原样。", error); }
        if (backup.Version != 1 || backup.Items is null || backup.Items.Length > 10000 || backup.Items.Any(item => item is null || string.IsNullOrEmpty(item.Identity)) || backup.Items.Select(item => item.Identity).Distinct().Count() != backup.Items.Length)
            throw new InvalidOperationException("图标排列备份内容无效。");
        using var view = Open();
        var before = view.Read();
        if (before.Monitor != backup.Monitor || before.Origin != backup.Origin) throw new InvalidOperationException("显示器布局已变化，暂时无法恢复这份图标排列。");
        var available = before.Icons.Select(icon => icon.Identity).ToHashSet(StringComparer.Ordinal);
        var matches = backup.Items.Where(item => available.Contains(item.Identity)).ToArray();
        if (matches.Any(item => !before.Monitor.Contains(item.Position))) throw new InvalidOperationException("备份中有超出当前主屏幕的图标位置。");
        if (matches.Length == 0) return "备份中的图标已不存在，当前图标排列保持原样。";
        var rollback = Backup(before, before.Icons.Where(icon => matches.Any(item => item.Identity == icon.Identity)));
        try
        {
            view.SetOptions(0, before.ViewOptions | 2);
            view.Position(matches);
            view.SetOptions(backup.FolderFlags, backup.ViewOptions);
            await VerifyAsync(view, matches, cancellation);
            Save(backup with { LayoutSide = null, LayoutDensity = null });
        }
        catch (Exception error) { await RollbackAsync(view, rollback, error); throw; }
        var skipped = backup.Items.Length - matches.Length;
        return $"已恢复 {matches.Length} 个图标到上一次整理前的位置。" + (skipped == 0 ? "" : $"{skipped} 个旧图标已不存在，已略过。");
    }
    internal IconScene ReadScene() { using var view = Open(); return view.Read(); }
    internal (string Side, string Density) ReadConfiguration()
    {
        var bytes = ReadBackupBytes();
        var backup = bytes is null ? null : JsonSerializer.Deserialize<IconBackup>(bytes, JsonData.Options);
        return backup is { Version: 1, LayoutSide: "left" or "right", LayoutDensity: "normal" or "compact" or "spacious" }
            ? (backup.LayoutSide, backup.LayoutDensity) : ("right", "normal");
    }
    public string DescribeConfiguration()
    {
        try
        {
            var bytes = ReadBackupBytes();
            var backup = bytes is null ? null : JsonSerializer.Deserialize<IconBackup>(bytes, JsonData.Options);
            string visibility;
            try { using var view = Open(); visibility = view.ReadVisible() ? "当前 Windows 桌面图标可见。" : "当前 Windows 桌面图标已隐藏。"; }
            catch (Exception) { visibility = "当前 Windows 桌面图标可见性暂不可用，不能推断已隐藏。"; }
            return visibility + (backup is { Version: 1, LayoutSide: "left" or "right", LayoutDensity: "normal" or "compact" or "spacious" }
                ? $"上次成功整理：target={backup.LayoutSide}，anchor={backup.LayoutDensity}。只改间距时保留该方向，只改方向时保留该间距。"
                : "没有活动的图标排列设置；默认 right、normal。");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        { return "暂时无法读取上次图标排列设置；默认 right、normal。"; }
    }
    private static IconBackup Backup(IconScene scene, IEnumerable<DesktopIcon> icons) => new(1, scene.Monitor, scene.Origin, scene.FolderFlags, scene.ViewOptions, icons.Select(icon => new IconPlacement(icon.Identity, icon.Position)).ToArray());
    private static async Task VerifyAsync(IDesktopIconView view, IconPlacement[] placements, CancellationToken cancellation)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            var current = view.Read().Icons.ToDictionary(icon => icon.Identity, icon => icon.Position, StringComparer.Ordinal);
            if (placements.All(item => current.TryGetValue(item.Identity, out var point) && point == item.Position)) return;
            await Task.Delay(50, cancellation);
        }
        throw new InvalidOperationException("Windows 没有保留预期的图标位置，已尝试恢复原排列。");
    }
    private static async Task RollbackAsync(IDesktopIconView view, IconBackup before, Exception error)
    {
        try
        {
            var current = view.Read();
            var identities = current.Icons.Select(icon => icon.Identity).ToHashSet(StringComparer.Ordinal);
            var matches = before.Items.Where(item => identities.Contains(item.Identity)).ToArray();
            if ((current.FolderFlags & 5) == (before.FolderFlags & 5) && (current.ViewOptions & 2) == (before.ViewOptions & 2) &&
                matches.All(item => current.Icons.Single(icon => icon.Identity == item.Identity).Position == item.Position)) return;
            view.SetOptions(0, current.ViewOptions | 2);
            view.Position(matches);
            view.SetOptions(before.FolderFlags, before.ViewOptions);
            await VerifyAsync(view, matches, CancellationToken.None);
        }
        catch (Exception rollback) { throw new InvalidOperationException("图标整理未完成，原排列也未能完全恢复；保留了备份，请说“恢复图标排列”重试。", new AggregateException(error, rollback)); }
    }
    private byte[]? ReadBackupBytes()
    {
        if (!File.Exists(_backupPath)) return null;
        if (new FileInfo(_backupPath).Length > 16_777_216) throw new InvalidOperationException("图标备份过大。");
        return File.ReadAllBytes(_backupPath);
    }
    private void Save(IconBackup backup) => WriteAtomically(JsonSerializer.SerializeToUtf8Bytes(backup, JsonData.Options));
    private void RestoreBackupFile(byte[]? previous) { if (previous is null) File.Delete(_backupPath); else WriteAtomically(previous); }
    private void WriteAtomically(byte[] bytes)
    {
        Directory.CreateDirectory(dataRoot);
        var temp = _backupPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, bytes); File.Move(temp, _backupPath, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
