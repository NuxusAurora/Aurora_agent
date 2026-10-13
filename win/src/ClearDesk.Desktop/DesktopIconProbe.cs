using System.IO;
using System.Text.Json;
using System.Windows;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class DesktopIconProbe
{
    public static async Task RunAsync(string output, string mode, DesktopIconService icons, MainWindow window)
    {
        Directory.CreateDirectory(output);
        try
        {
            if (mode == "--icons-probe") Save(output, "icons-probe.json", icons.ReadScene());
            else if (mode == "--icons-service-smoke") await CheckServiceAsync(output);
            else await CheckNativeAsync(output, icons, window, mode == "--icons-ai-smoke");
            Application.Current.Shutdown(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    private static void Save(string output, string name, object value) => File.WriteAllText(Path.Combine(output, name), JsonSerializer.Serialize(value, JsonData.Options));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static bool Same(IconScene first, IconScene second) => first.Icons.OrderBy(icon => icon.Identity).SequenceEqual(second.Icons.OrderBy(icon => icon.Identity)) && first.FolderFlags == second.FolderFlags && first.ViewOptions == second.ViewOptions;
    private static async Task CheckNativeAsync(string output, DesktopIconService icons, MainWindow window, bool ai)
    {
        var before = icons.ReadScene();
        Require(before.Icons.Any(icon => before.Monitor.Contains(icon.Position)), "没有可验证的主屏图标。");
        Save(output, "before.json", before);
        var originalBackup = new IconBackup(1, before.Monitor, before.Origin, before.FolderFlags, before.ViewOptions, before.Icons.Where(icon => before.Monitor.Contains(icon.Position)).Select(icon => new IconPlacement(icon.Identity, icon.Position)).ToArray());
        Save(output, "original-recovery.json", originalBackup);
        async Task RestoreOriginal()
        {
            File.Copy(Path.Combine(output, "original-recovery.json"), Path.Combine(output, "data", "icon-layout-backup.json"), true);
            await icons.RestoreAsync(CancellationToken.None);
        }
        ActionPlan? plan = null; ExecutionReport? report = null;
        var changed = false;
        try
        {
            if (ai)
            {
                await icons.ArrangeAsync("left", "normal", CancellationToken.None);
                changed = true;
                var request = "把图标再排紧凑一点，方向保持之前的。";
                var run = await window.RunRequestAsync(request);
                plan = run.Plan; report = run.Report;
                Require(plan?.Actions is [{ Kind: "arrange_icons", Target: "left", Anchor: "compact" }] && report?.Success == true, "真实 AI 没有保留方向并执行紧凑细调。");
            }
            else await icons.ArrangeAsync("right", "normal", CancellationToken.None);
            changed = true;
            var right = icons.ReadScene();
            Require(before.Icons.Select(icon => icon.Identity).ToHashSet().SetEquals(right.Icons.Select(icon => icon.Identity)), "整理改变了图标身份或数量。");
            Require(!Same(before, right), "实际图标位置没有改变。");
            Save(output, ai ? "adjusted.json" : "right.json", right);
            await icons.RestoreAsync(CancellationToken.None); changed = false;
            if (ai)
            {
                // AI fine adjustment backed up the left-normal arrangement.
                // Recreate the original backup to return the real desktop fully.
                changed = true;
                await RestoreOriginal(); changed = false;
            }
            Require(Same(before, icons.ReadScene()), "原生图标排列或 Shell 标志未恢复。");
            if (!ai)
            {
                await icons.ArrangeAsync("left", "compact", CancellationToken.None); changed = true;
                Save(output, "left.json", icons.ReadScene());
                await icons.RestoreAsync(CancellationToken.None); changed = false;
                Require(Same(before, icons.ReadScene()), "左侧排列后未恢复原始位置。");
            }
            Save(output, ai ? "icons-ai-smoke.json" : "icons-smoke.json", new { passed = true, real_shell = true, real_ai = ai, fine_adjustment_keeps_side = ai, identities_preserved = true, positions_read_back = true, original_restored = true, folder_options_restored = true, plan, report });
        }
        finally
        {
            // Even a failed AI-result assertion may follow a completed action.
            if (changed || !Same(before, icons.ReadScene())) await RestoreOriginal();
        }
    }
    private static async Task CheckServiceAsync(string output)
    {
        var root = Path.Combine(output, "fake-data");
        var fixture = new Fixture();
        var original = fixture.Current;
        var service = new DesktopIconService(root, () => [], () => new FakeView(fixture));
        await service.ArrangeAsync("right", "normal", CancellationToken.None);
        Require(!Same(original, fixture.Current) && (fixture.Current.FolderFlags & 5) == 0 && (fixture.Current.ViewOptions & 2) != 0, "替换 Shell 的整理未生效。");
        // A new service instance proves recovery comes from disk, not memory.
        var restarted = new DesktopIconService(root, () => [], () => new FakeView(fixture));
        Require(restarted.DescribeConfiguration().Contains("target=right"), "重启后没有保存图标排列方向。");
        await restarted.RestoreAsync(CancellationToken.None);
        Require(Same(original, fixture.Current) && !restarted.DescribeConfiguration().Contains("target=right"), "重启后恢复未还原位置/标志/设置摘要。");
        await service.ArrangeAsync("right", "compact", CancellationToken.None);
        var beforeFailure = fixture.Current;
        var backupFile = Path.Combine(root, "icon-layout-backup.json");
        var bytes = File.ReadAllBytes(backupFile);
        File.WriteAllText(backupFile, "invalid JSON test fixture");
        Require(service.DescribeConfiguration().Contains("暂时无法读取"), "可选图标设置损坏阻断了 AI 上下文。");
        File.WriteAllBytes(backupFile, bytes);
        fixture.FailPosition = true;
        try { await service.ArrangeAsync("left", "spacious", CancellationToken.None); throw new InvalidOperationException("接受了注入的 Shell 故障。"); }
        catch (IOException) { }
        Require(Same(beforeFailure, fixture.Current) && File.ReadAllBytes(backupFile).SequenceEqual(bytes), "局部故障未回滚或覆盖了已有备份。");
        using (var cancellation = new CancellationTokenSource())
        {
            fixture.AfterPosition = cancellation.Cancel;
            try { await service.ArrangeAsync("left", "normal", cancellation.Token); throw new InvalidOperationException("未响应取消。"); }
            catch (OperationCanceledException) { }
        }
        Require(Same(beforeFailure, fixture.Current) && File.ReadAllBytes(backupFile).SequenceEqual(bytes), "取消未恢复原排列及已有备份。");
        var blocked = new DesktopIconService(root, () => [new(-10, -10, 2000, 2000)], () => new FakeView(fixture));
        try { await blocked.ArrangeAsync("right", "normal", CancellationToken.None); throw new InvalidOperationException("接受了无空间排列。"); }
        catch (ArgumentException) { }
        Require(Same(beforeFailure, fixture.Current) && File.ReadAllBytes(backupFile).SequenceEqual(bytes), "布局预检失败产生了副作用。");
        var newIcon = new DesktopIcon("new", "新增图标", new(700, 500));
        fixture.Current = fixture.Current with { Icons = [.. fixture.Current.Icons.Skip(1), newIcon] };
        await service.RestoreAsync(CancellationToken.None);
        Require(fixture.Current.Icons.Single(icon => icon.Identity == "new") == newIcon && fixture.Current.Icons.Where(icon => icon.Identity != "new").All(icon => original.Icons.Single(old => old.Identity == icon.Identity).Position == icon.Position), "恢复猜测旧身份或移动了新增图标。");
        var noBackup = new DesktopIconService(Path.Combine(output, "no-backup"), () => [], () => new FakeView(fixture));
        try { await noBackup.RestoreAsync(CancellationToken.None); throw new InvalidOperationException("不存在备份却报告恢复。"); }
        catch (InvalidOperationException error) when (error.Message.StartsWith("还没有")) { }
        var unwritableRoot = Path.Combine(output, "data-is-a-file"); File.WriteAllText(unwritableRoot, "test fixture");
        var unwritable = new DesktopIconService(unwritableRoot, () => [], () => new FakeView(fixture));
        var beforeWrite = fixture.Current;
        try { await unwritable.ArrangeAsync("left", "normal", CancellationToken.None); throw new InvalidOperationException("无法备份却移动了图标。"); }
        catch (IOException) { }
        Require(Same(beforeWrite, fixture.Current) && fixture.Opened == fixture.Disposed, "备份故障产生副作用或泄漏了 Shell 视图。");
        Save(output, "icons-service-smoke.json", new { passed = true, simulated_shell = true, restart_restores = true, remembered_direction = true, partial_failure_rolls_back = true, cancellation_rolls_back = true, old_backup_preserved = true, overflow_has_no_effect = true, new_and_removed_icons_handled = true, backup_failure_has_no_effect = true, views_disposed = true });
    }
    private sealed class Fixture
    {
        public IconScene Current = new([new("a", "A", new(10, 10)), new("b", "B", new(10, 70)), new("c", "C", new(10, 130))], new(0, 0, 800, 600), new(0, 0, 800, 560), new(0, 0), new(80, 100), 96, 0x100004, 1);
        public int Opened, Disposed;
        public bool FailPosition;
        public Action? AfterPosition;
    }
    private sealed class FakeView(Fixture fixture) : IDesktopIconView
    {
        private readonly bool _opened = Open(fixture);
        private static bool Open(Fixture fixture) { fixture.Opened++; return true; }
        public IconScene Read() => fixture.Current;
        public bool ReadVisible() => (fixture.Current.FolderFlags & 0x1000) == 0;
        public void SetVisible(bool visible) => fixture.Current = fixture.Current with { FolderFlags = visible ? fixture.Current.FolderFlags & ~0x1000u : fixture.Current.FolderFlags | 0x1000u };
        public void SetOptions(uint folderFlags, uint viewOptions) => fixture.Current = fixture.Current with { FolderFlags = (fixture.Current.FolderFlags & ~5u) | (folderFlags & 5), ViewOptions = (fixture.Current.ViewOptions & ~2u) | (viewOptions & 2) };
        public void Position(IconPlacement[] placements)
        {
            var applied = fixture.FailPosition ? placements.Take(1).ToArray() : placements;
            fixture.Current = fixture.Current with { Icons = fixture.Current.Icons.Select(icon => applied.FirstOrDefault(item => item.Identity == icon.Identity) is { } match ? icon with { Position = match.Position } : icon).ToArray() };
            if (fixture.FailPosition) { fixture.FailPosition = false; throw new IOException("injected partial Shell failure"); }
            var callback = fixture.AfterPosition; fixture.AfterPosition = null; callback?.Invoke();
        }
        public void Dispose() { if (_opened) fixture.Disposed++; }
    }
}
