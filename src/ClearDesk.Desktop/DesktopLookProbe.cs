using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class DesktopLookProbe
{
    public static async Task RunAsync(string output, string mode, DesktopLookService looks, DockHost dock, DesktopIconService icons, MainWindow main, DesktopController controller)
    {
        Directory.CreateDirectory(output);
        try
        {
            await CheckServiceAsync(output);
            await CheckNativeAsync(output, mode != "--look-smoke", mode == "--rain-ai-smoke", looks, dock, icons, main, controller);
            Application.Current.Shutdown(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Save(string output, string name, object value) => File.WriteAllText(Path.Combine(output, name), JsonSerializer.Serialize(value, JsonData.Options));
    private static bool Same(DockSettings first, DockSettings second) => first.Enabled == second.Enabled && first.Style == second.Style && first.IconSize == second.IconSize && first.Items.SequenceEqual(second.Items);
    private static bool SameScene(IconScene first, IconScene second) => first.Icons.OrderBy(icon => icon.Identity).SequenceEqual(second.Icons.OrderBy(icon => icon.Identity)) && first.FolderFlags == second.FolderFlags && first.ViewOptions == second.ViewOptions;
    private static void Capture(Window window, string path)
    {
        window.UpdateLayout(); ConversationOnly(window, window is DockWindow);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window is DockWindow ? (Visual)window.Content : window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
    }
    private static void ConversationOnly(DependencyObject root, bool dock)
    {
        Require(root is not (Slider or ComboBox) && (root is not Button button || dock && button.Tag is string item && DockSettings.IsItemId(item)), "调整入口不能引入额外手动控制。");
        for (var n = 0; n < VisualTreeHelper.GetChildrenCount(root); n++) ConversationOnly(VisualTreeHelper.GetChild(root, n), dock);
    }
    private static async Task CheckNativeAsync(string output, bool ai, bool rainOnly, DesktopLookService looks, DockHost dock, DesktopIconService icons, MainWindow main, DesktopController controller)
    {
        var before = icons.ReadScene();
        var recovery = new IconBackup(1, before.Monitor, before.Origin, before.FolderFlags, before.ViewOptions, before.Icons.Where(icon => before.Monitor.Contains(icon.Position)).Select(icon => new IconPlacement(icon.Identity, icon.Position)).ToArray());
        Save(output, "original-recovery.json", recovery);
        var plans = new List<ActionPlan?>(); var reports = new List<ExecutionReport?>();
        var native = new List<object>();
        async Task CheckDock(string name)
        {
            await dock.Ready;
            await main.Dispatcher.InvokeAsync(() => dock.Window?.UpdateLayout(), System.Windows.Threading.DispatcherPriority.Render);
            Require(dock.Window is not null, "底栏窗口未创建。");
            native.Add(DesktopLayer.Verify(dock.Window!));
            Capture(dock.Window!, Path.Combine(output, name + ".png"));
            foreach (var widget in Application.Current.Windows.OfType<WidgetWindow>())
            { native.Add(DesktopLayer.Verify(widget)); Capture(widget, Path.Combine(output, name + "-" + widget.Model.Id + ".png")); }
        }
        try
        {
            await CheckDock("initial");
            if (rainOnly)
            {
                var rain = await main.RunRequestAsync("换成清爽 Rainmeter 风格，把时钟字号调到 50，再保存成我的清晨桌面。");
                plans.Add(rain.Plan); reports.Add(rain.Report);
                Save(output, "rain-trace.json", new { rain.Plan, rain.Report, response = (main.FindName("Result") as TextBlock)?.Text });
                Require(rain.Report?.Success == true && rain.Plan!.Actions.Any(action => action.Kind == "apply_template" && action.Target == "rain-calm"), "一句话 Rainmeter 模板及细调没有成功执行。");
                var saved = looks.Snapshot.Personal.Single(template => template.Name == "清晨桌面" || template.Name == "我的清晨桌面");
                Require(saved.Widgets!.Single(widget => widget.Kind == "clock").FontSize == 50 && saved.Dock.IconSize == 40, "Rainmeter 整套模板保存不完整。");
                await CheckDock("rain-calm-ai");
            }
            else if (ai)
            {
                var first = await main.RunRequestAsync("换成深色 Mac 模板，把底栏图标设为 52，只留下 VS Code 和 B 站，VS Code 在前，保存为夜猫工作台。");
                plans.Add(first.Plan); reports.Add(first.Report);
                Require(first.Report?.Success == true, "真实 AI 模板及保存请求未完成。");
                var saved = looks.Snapshot.Personal.Single(template => template.Name == "夜猫工作台");
                Require(saved.Dock.Style == "dark" && saved.Dock.IconSize == 52 && saved.Dock.Items.SequenceEqual(new[] { "vscode", "bilibili" }) && saved.IconSide == "right" && saved.IconDensity == "compact", "AI 模板细调及捕获不一致。");
                await CheckDock("personal");
                var second = await main.RunRequestAsync("使用专注办公模板。"); plans.Add(second.Plan); reports.Add(second.Report);
                Require(second.Report?.Success == true && looks.Snapshot.Dock.Items.SequenceEqual(new[] { "codex", "word", "vscode" }), "AI 不能切换办公模板。");
                var third = await main.RunRequestAsync("切回我的夜猫工作台模板。"); plans.Add(third.Plan); reports.Add(third.Report);
                Require(third.Report?.Success == true && Same(saved.Dock, looks.Snapshot.Dock), "AI 没有按名称恢复个人模板。");
                await CheckDock("personal-recalled");
            }
            else
            {
                foreach (var template in DesktopLooks.Templates)
                {
                    var applied = await controller.ExecuteAsync(new("", [new("apply_template", Target: template.Id)]), controller.Snapshot.Revision);
                    Require(applied.Success && controller.Snapshot.Widgets.Any(widget => widget.Kind == "clock"), "整套模板未创建时钟布局。");
                    await CheckDock(template.Id);
                }
            }
            var oldContainer = DesktopLayer.GetParent(new WindowInteropHelper(dock.Window!).Handle);
            looks.Configure(new("configure_dock", Enabled: false), CancellationToken.None);
            Require(dock.Window is null && !IsWindow(oldContainer), "隐藏底栏没有释放原生容器。");
            looks.Configure(new("configure_dock", Enabled: true), CancellationToken.None); await CheckDock("restored");
            Require(Same(new LookStore(Path.Combine(output, "data")).Load().Dock, looks.Snapshot.Dock), "实际外观配置未落盘。");
            Capture(main, Path.Combine(output, "main.png"));
            var clock = Application.Current.Windows.OfType<WidgetWindow>().Single(widget => widget.Model.Kind == "clock");
            Require(clock.ClockRunning, "时钟没有刷新真实本机时间。");
            var removeClock = await controller.ExecuteAsync(new("", [new("set_clock_count", Count: 0)]), controller.Snapshot.Revision);
            Require(removeClock.Success && !clock.ClockRunning, "移除时钟未停止计时器。");
            var undoClock = await controller.ExecuteAsync(new("", [new("undo")]), controller.Snapshot.Revision);
            Require(undoClock.Success && Application.Current.Windows.OfType<WidgetWindow>().Single(widget => widget.Model.Kind == "clock").ClockRunning, "撤销没有恢复独立时钟。");
        }
        finally
        {
            if (!SameScene(before, icons.ReadScene()))
            { File.Copy(Path.Combine(output, "original-recovery.json"), Path.Combine(output, "data", "icon-layout-backup.json"), true); await icons.RestoreAsync(CancellationToken.None); }
        }
        Require(SameScene(before, icons.ReadScene()), "验收没有恢复用户原图标位置与标志。");
        Save(output, rainOnly ? "rain-ai-smoke.json" : ai ? "look-ai-smoke.json" : "look-smoke.json", new { passed = true, real_ai = ai, real_shell = true, single_conversation_input = true, icon_only_clickable_dock = true, original_icons_restored = true, hide_releases_container = true, saved_to_disk = true, native, plans, reports, state = looks.Snapshot, widgets = controller.Snapshot, icons = dock.Window!.Icons.Select(icon => new { icon.Item, icon.Name, icon.Available, image_loaded = icon.Image is not null }) });
    }
    private static async Task CheckServiceAsync(string output)
    {
        var root = Path.Combine(output, "service-fixture");
        var fixture = new Fixture(); var surface = new Surface(); var store = new Store();
        var icons = new DesktopIconService(root, () => [], () => new View(fixture));
        using var looks = new DesktopLookService(store, surface, icons); looks.Start();
        await looks.ApplyTemplateAsync("focus", CancellationToken.None);
        looks.Configure(new("configure_dock", FontSize: 60), CancellationToken.None);
        looks.SaveTemplate("测试办公", DesktopState.Initial, new(0, 0, 1920, 1040), CancellationToken.None);
        var personal = looks.Snapshot.Personal.Single();
        Require(personal.Dock.IconSize == 60 && personal.IconSide == "left", "个人模板没有捕获实际方向和大小。");
        await looks.ApplyTemplateAsync("mac-night", CancellationToken.None);
        await looks.ApplyTemplateAsync("测试办公", CancellationToken.None);
        Require(Same(looks.Snapshot.Dock, personal.Dock), "个人模板不能重复调用。");
        var snapshot = looks.Snapshot; snapshot.Dock.Items[0] = "invalid"; snapshot.Personal[0].Dock.Items[0] = "invalid";
        Require(looks.Snapshot.Dock.Items[0] == "codex" && looks.Snapshot.Personal[0].Dock.Items[0] == "codex", "外观快照没有隔离嵌套数组。");
        var before = looks.Snapshot.Dock;
        surface.FailNext = true;
        try { looks.Configure(new("configure_dock", Anchor: "dark"), CancellationToken.None); throw new Exception("表面故障未拒绝"); } catch (IOException) { }
        Require(Same(before, looks.Snapshot.Dock) && Same(before, surface.Current), "表面故障未恢复旧配置。");
        store.FailNext = true;
        try { looks.Configure(new("configure_dock", Anchor: "dark"), CancellationToken.None); throw new Exception("存储故障未拒绝"); } catch (IOException) { }
        Require(Same(before, looks.Snapshot.Dock) && Same(before, surface.Current), "存储故障未恢复旧底栏。");
        fixture.FailNext = true;
        try { await looks.ApplyTemplateAsync("mac-night", CancellationToken.None); throw new Exception("图标故障未拒绝"); } catch (IOException) { }
        Require(Same(before, looks.Snapshot.Dock) && Same(before, surface.Current), "图标故障没有回滚底栏。");
        using (var cancel = new CancellationTokenSource())
        {
            surface.OnApply = setting => { if (setting.Style == "dark") cancel.Cancel(); };
            try { looks.Configure(new("configure_dock", Anchor: "dark"), cancel.Token); throw new Exception("取消未停止"); } catch (OperationCanceledException) { }
            surface.OnApply = null; Require(Same(before, surface.Current) && Same(before, looks.Snapshot.Dock), "表面变更后取消未回滚。");
        }
        using (var cancel = new CancellationTokenSource())
        {
            var iconBefore = icons.ReadScene();
            fixture.AfterPosition = () => { fixture.AfterPosition = null; cancel.Cancel(); };
            try { await looks.ApplyTemplateAsync("mac-night", cancel.Token); throw new Exception("图标定位后取消未停止"); } catch (OperationCanceledException) { }
            Require(Same(before, surface.Current) && Same(before, looks.Snapshot.Dock) && SameScene(iconBefore, icons.ReadScene()), "模板取消没有恢复底栏和图标。");
        }
        try { looks.ValidatePlan(new("", [new("open_website", Url: "https://www.bilibili.com/"), new("apply_template", Target: "missing")])); throw new Exception("未知模板未拒绝"); } catch (ArgumentException) { }
        try { looks.SaveTemplate("清爽 Mac", DesktopState.Initial, new(0, 0, 1920, 1040), CancellationToken.None); throw new Exception("内置覆盖未拒绝"); } catch (ArgumentException) { }
        var disk = new LookStore(Path.Combine(output, "disk-fixture")); disk.Save(looks.Snapshot);
        using var restarted = new DesktopLookService(disk, new Surface(), icons);
        Require(Same(restarted.Snapshot.Dock, before) && restarted.Snapshot.Personal.Single().Name == "测试办公", "重启后设置或个人模板丢失。");
        Require(fixture.Opened == fixture.Disposed, "替换 Shell 视图未释放。");
        Save(output, "look-service-smoke.json", new { passed = true, template_capture = true, restart_persistence = true, snapshots_isolated = true, surface_failure_rolled_back = true, storage_failure_rolled_back = true, icon_failure_rolled_back = true, cancellation_rolled_back = true, unknown_template_preflight = true, builtin_preserved = true, views_released = true });
    }
    private sealed class Store : ILookStore
    {
        private DesktopLookState _state = DesktopLookState.Initial; public bool FailNext;
        public DesktopLookState Load() => _state.Copy();
        public void Save(DesktopLookState state) { if (FailNext) { FailNext = false; throw new IOException("test storage failure"); } _state = state.Copy(); }
    }
    private sealed class Surface : IDockSurface
    {
        public DockSettings Current = DockSettings.Initial; public bool FailNext; public Action<DockSettings>? OnApply;
        public void Apply(DockSettings settings) { Current = settings.Copy(); if (FailNext) { FailNext = false; throw new IOException("test surface failure"); } OnApply?.Invoke(settings); }
        public void Dispose() { }
    }
    private sealed class Fixture
    {
        public IconScene Scene = new([new("test-1", "Alpha", new(0, 0)), new("test-2", "Beta", new(0, 100))], new(0, 0, 1920, 1080), new(0, 0, 1920, 1040), new(0, 0), new(100, 100), 96, 4, 1);
        public bool FailNext; public int Opened, Disposed; public Action? AfterPosition;
    }
    private sealed class View : IDesktopIconView
    {
        private readonly Fixture _fixture;
        public View(Fixture fixture) { _fixture = fixture; fixture.Opened++; }
        public IconScene Read() => _fixture.Scene with { Icons = [.. _fixture.Scene.Icons] };
        public bool ReadVisible() => (_fixture.Scene.FolderFlags & 0x1000) == 0;
        public void SetVisible(bool visible) => _fixture.Scene = _fixture.Scene with { FolderFlags = visible ? _fixture.Scene.FolderFlags & ~0x1000u : _fixture.Scene.FolderFlags | 0x1000u };
        public void SetOptions(uint flags, uint options) => _fixture.Scene = _fixture.Scene with { FolderFlags = flags, ViewOptions = options };
        public void Position(IconPlacement[] items)
        {
            if (_fixture.FailNext) { _fixture.FailNext = false; throw new IOException("test icon failure"); }
            _fixture.Scene = _fixture.Scene with { Icons = _fixture.Scene.Icons.Select(icon => items.FirstOrDefault(item => item.Identity == icon.Identity) is { } item ? icon with { Position = item.Position } : icon).ToArray() };
            _fixture.AfterPosition?.Invoke();
        }
        public void Dispose() => _fixture.Disposed++;
    }
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr handle);
}
