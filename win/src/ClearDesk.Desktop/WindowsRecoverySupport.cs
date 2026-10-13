using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Aurora.Recovery;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal sealed class WindowsRecoveryCodec : IRecoveryCodec
{
    public byte[] Protect(byte[] bytes) => Transform(bytes, false);
    public byte[] Unprotect(byte[] bytes) => Transform(bytes, true);
    private static byte[] Transform(byte[] bytes, bool decrypt)
    {
        var input = new Blob { Length = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) }; Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            var success = decrypt ? CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptProtectData(ref input, "Aurora recovery", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!success) throw new InvalidDataException("恢复日志无法验证或解密；原日志已保留，未重置。");
            var result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally
        {
            for (var i = 0; i < input.Length; i++) Marshal.WriteByte(input.Data, i, 0); Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero) { for (var i = 0; i < output.Length; i++) Marshal.WriteByte(output.Data, i, 0); LocalFree(output.Data); }
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
}

internal sealed class RecoveryStateStore(StateStore inner, string dataRoot, DesktopSettingsRecovery recovery) : IStateStore
{
    public void Save(DesktopState state)
    {
        if (state.Widgets.Any(widget => widget.Kind == "custom")) recovery.RecordWidgetStorage();
        recovery.Change(Path.Combine(dataRoot, "desktop.json"), "组件及布局配置",
            JsonSerializer.SerializeToUtf8Bytes(state, JsonData.Options), () => inner.Save(state));
    }
}
internal sealed class RecoveryLookStore(LookStore inner, string dataRoot, DesktopSettingsRecovery recovery) : ILookStore
{
    public DesktopLookState Load() => inner.Load();
    public void Save(DesktopLookState state) => recovery.Change(Path.Combine(dataRoot, "look.json"), "底栏及个人模板",
        JsonSerializer.SerializeToUtf8Bytes(state.Validate(), JsonData.Options), () => inner.Save(state));
}

internal sealed class RecoveryIcons(Func<IDesktopIconView>? factory = null) : IRecoveryTarget
{
    private sealed record Snapshot(IconRect Monitor, IconPoint Origin, uint FolderFlags, uint ViewOptions, bool Visible, IconPlacement[] Items);
    private IDesktopIconView Open() => factory?.Invoke() ?? ShellDesktopIcons.Open();
    public byte[]? Read(string target)
    {
        using var view = Open(); var scene = view.Read();
        return JsonSerializer.SerializeToUtf8Bytes(new Snapshot(scene.Monitor, scene.Origin, scene.FolderFlags, scene.ViewOptions, view.ReadVisible(),
            scene.Icons.OrderBy(i => i.Identity, StringComparer.Ordinal).Select(i => new IconPlacement(i.Identity, i.Position)).ToArray()), JsonData.Options);
    }
    public void Restore(string target, byte[]? snapshot)
    {
        var saved = JsonSerializer.Deserialize<Snapshot>(snapshot!, JsonData.Options) ?? throw new InvalidDataException("图标恢复快照无效。");
        using var view = Open(); var current = view.Read();
        if (current.Monitor != saved.Monitor || current.Origin != saved.Origin ||
            !current.Icons.Select(i => i.Identity).Order(StringComparer.Ordinal).SequenceEqual(saved.Items.Select(i => i.Identity)))
            throw new InvalidOperationException("显示器或桌面图标身份已变化，保留当前排列。");
        view.SetOptions(0, current.ViewOptions | 2); view.Position(saved.Items); view.SetOptions(saved.FolderFlags, saved.ViewOptions); view.SetVisible(saved.Visible);
        var observed = view.Read().Icons.ToDictionary(i => i.Identity, i => i.Position);
        if (view.ReadVisible() != saved.Visible || saved.Items.Any(i => !observed.TryGetValue(i.Identity, out var position) || i.Position != position))
            throw new InvalidOperationException("部分图标状态未恢复，恢复记录仍保留。");
    }
}

internal sealed class RecoveryWallpaper(WindowsWallpaper inner, RecoveryJournal recovery) : IWallpaperAdapter, IRecoveryTarget
{
    public ImageInformation Inspect(string path) => inner.Inspect(path);
    public ToolImage Preview(string path) => inner.Preview(path);
    public string Analyze(string path, string position) => inner.Analyze(path, position);
    public async Task<string> SetAsync(string path, string position, CancellationToken cancellation)
    {
        var id = await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => recovery.Begin("wallpaper:desktop", "Windows壁纸及适配方式"));
        try { return await inner.SetAsync(path, position, cancellation); }
        finally { await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => recovery.Complete(id)); }
    }
    public byte[]? Read(string target)
    {
        var snapshot = WindowsWallpaper.Capture();
        return JsonSerializer.SerializeToUtf8Bytes(snapshot with { Monitors = snapshot.Monitors.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value) }, JsonData.Options);
    }
    public void Restore(string target, byte[]? snapshot)
    {
        var saved = JsonSerializer.Deserialize<WindowsWallpaper.Snapshot>(snapshot!, JsonData.Options) ?? throw new InvalidDataException("壁纸恢复快照无效。");
        if (saved.Monitors.Values.Any(path => path.Length > 0 && !File.Exists(path))) throw new IOException("原壁纸文件已不存在，未更换当前壁纸。");
        WindowsWallpaper.Restore(saved);
    }
}

internal sealed class RecoveryExternalActions(WindowsActions inner, string dataRoot, RecoveryJournal recovery) : IExternalActions
{
    public void ValidatePlan(ActionPlan plan) => inner.ValidatePlan(plan);
    public ActionPlan ExpandPlan(ActionPlan plan, DesktopState state, ScreenArea screen) => inner.ExpandPlan(plan, state, screen);
    public async Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
    {
        if (action.Kind is "arrange_icons" or "restore_icons" or "set_icons_visible" or "apply_template")
        {
            var id = recovery.Begin("icons:desktop", "桌面图标排列及可见性");
            var backupPath = Path.Combine(dataRoot, "icon-layout-backup.json");
            var fileId = recovery.Begin(RecoveryJournal.FileTarget(backupPath), "图标排列的旧备份");
            try { return await inner.ExecuteAsync(action, state, screen, cancellation); }
            finally { recovery.Complete(fileId); recovery.Complete(id); }
        }
        if (action.Kind is "open_website" or "open_app" or "media_control")
            recovery.RecordIrreversible("动作 " + action.Kind + "：外部应用、网页或媒体操作无法可靠逆转");
        if (action.Kind == "import_lrc") recovery.RecordIrreversible("歌词导入：重载会清空本次导入，旧会话的歌词状态没有持久快照");
        return await inner.ExecuteAsync(action, state, screen, cancellation);
    }
}

internal sealed class RecoveryDockLauncher(IDockLauncher inner, RecoveryJournal recovery) : IDockLauncher
{
    public string Open(string id) { recovery.RecordIrreversible("底栏打开外部入口：无法可靠逆转"); return inner.Open(id); }
}
