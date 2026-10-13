using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit test mode only. Launch requests are recorded; desktop files and software are untouched.
internal static class DockInteractionProbe
{
    internal sealed class Launcher : IDockLauncher
    {
        internal readonly List<string> Opened = [];
        internal bool FailNext;
        public string Open(string id)
        {
            if (FailNext) { FailNext = false; throw new IOException("测试入口暂时不可用。"); }
            Opened.Add(id); return "已发送测试打开请求。";
        }
    }
    internal static async Task RunAsync(string output, DockHost dock, DesktopLookService looks, DockEntries entries, IDockLauncher launcher, MainWindow main, DesktopController controller)
    {
        Directory.CreateDirectory(output);
        try
        {
            var fake = (Launcher)launcher; var busy = false; var errors = new List<string>();
            var interactions = new DockInteractions(looks, entries, launcher, () => busy || main.IsBusy, error => { errors.Add(error); main.ShowExternalError(error); });
            dock.Bind(interactions);
            async Task Ready()
            {
                await dock.Ready;
                await main.Dispatcher.InvokeAsync(() => { dock.Window?.UpdateLayout(); dock.Window?.InputWindow.UpdateLayout(); }, DispatcherPriority.Render);
            }
            Button[] Buttons() => Descendants(dock.Window!.InputWindow).OfType<Button>().ToArray();
            await Ready();
            Require(dock.Window is not null && Buttons().Length == 5, "底栏未提供可点击的图标入口。");
            Require(!Descendants(dock.Window!).OfType<TextBlock>().Any(text => text.IsVisible && text.Text.Length > 0), "底栏仍有图标名称。");
            var native = DesktopLayer.Verify(dock.Window!);
            Require(JsonSerializer.SerializeToElement(native).GetProperty("transparent_background").GetBoolean(), "底栏容器未启用透明背景。");
            Require(!JsonSerializer.SerializeToElement(DesktopLayer.Verify(main)).GetProperty("transparent_background").GetBoolean(), "透明模式影响了主输入框。");
            Capture(dock.Window!, Path.Combine(output, "icons-only.png"));
            Buttons().Single(button => (string)button.Tag == "vscode").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Require(fake.Opened.SequenceEqual(["vscode"]), "实际按钮没有发出正确的打开请求。");
            fake.FailNext = true;
            Buttons()[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Require(errors.Last() == "测试入口暂时不可用。" && main.Feedback.Text == errors.Last(), "打开失败没有交给输入框反馈。");
            var fixtureRoot = Path.Combine(output, "fixtures"); Directory.CreateDirectory(fixtureRoot);
            var file = Path.Combine(fixtureRoot, "验收笔记.txt"); File.WriteAllText(file, "原桌面内容，固定或移除不得改变。");
            var folder = Path.Combine(fixtureRoot, "验收文件夹"); Directory.CreateDirectory(folder);
            var original = File.ReadAllBytes(file);
            Require(dock.Window!.AcceptDrop(new DataObject(DataFormats.FileDrop, new[] { file }), new Point(dock.Window.Width, 20)) == DragDropEffects.Copy, "桌面文件拖入未固定。");
            await Ready();
            var id = entries.Snapshot.Single().Id;
            Require(looks.Snapshot.Dock.Items.Last() == id && entries.LaunchTarget(id) == file, "拖入位置或入口解析错误。");
            Require(dock.Window!.AcceptDrop(new DataObject(DataFormats.FileDrop, new[] { file }), new Point(dock.Window.Width, 20)) == DragDropEffects.Copy, "重复固定失败。");
            Require(looks.Snapshot.Dock.Items.Count(item => item == id) == 1 && entries.Snapshot.Length == 1, "重复固定制造了多个入口。");
            await Ready();
            Require(dock.Window!.AcceptDrop(new DataObject(DockDropData.ItemFormat, id), new Point(0, 20)) == DragDropEffects.Move, "底栏排序未接受内部拖动。");
            Require(looks.Snapshot.Dock.Items[0] == id, "底栏排序没有生效。");
            await Ready();
            Buttons()[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Require(fake.Opened.Last() == id, "固定入口不能单击打开。");
            var shellFile = ShellData(file);
            Require(DockDropData.Read(shellFile).SequenceEqual([file]), "Explorer Shell 拖动路径解析不一致。");
            Require(dock.Window!.AcceptDrop(new DataObject(DataFormats.FileDrop, new[] { folder }), new Point(0, 20)) == DragDropEffects.Copy, "桌面文件夹不能固定。");
            const string computer = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
            var virtualData = ShellData(computer);
            Require(DockDropData.ShellName(DockDropData.Read(virtualData).Single()) == "此电脑", "虚拟桌面图标未识别。");
            Require(dock.Window!.AcceptDrop(virtualData, new Point(0, 20)) == DragDropEffects.Copy, "此电脑不能固定。");
            await Ready();
            var before = looks.Snapshot.Dock.Items;
            busy = true;
            Require(dock.Window!.AcceptDrop(new DataObject(DockDropData.ItemFormat, id), new Point(0, 20)) == DragDropEffects.None && looks.Snapshot.Dock.Items.SequenceEqual(before), "AI 调整途中允许了冲突的拖动。");
            busy = false;
            var beforeRegistry = entries.Snapshot;
            string[] extra = Enumerable.Range(1, 6).Select(n => Path.Combine(fixtureRoot, "容量验收" + n + ".txt")).ToArray();
            foreach (var path in extra) File.WriteAllText(path, "测试");
            Require(dock.Window!.AcceptDrop(new DataObject(DataFormats.FileDrop, extra), new Point(0, 20)) == DragDropEffects.None && looks.Snapshot.Dock.Items.SequenceEqual(before) && entries.Snapshot.SequenceEqual(beforeRegistry), "容量失败未回滚入口目录和底栏。");
            var outside = Path.Combine(output, "非桌面.txt"); File.WriteAllText(outside, "测试");
            var nested = Path.Combine(folder, "非桌面子文件.txt"); File.WriteAllText(nested, "测试");
            foreach (var target in new[] { outside, nested, @"\\server\share\入口.lnk", "::{00000000-0000-0000-0000-000000000000}" })
                Require(!interactions.Handle(new(DockIntentKind.Pin, Targets: [target])) && looks.Snapshot.Dock.Items.SequenceEqual(before) && entries.Snapshot.SequenceEqual(beforeRegistry), "接受了未授权的入口路径。");
            var malformed = new DataObject("Shell IDList Array", new MemoryStream([1, 0, 0, 0, 255, 255, 255, 127]));
            Require(dock.Window!.AcceptDrop(malformed, new Point(0, 20)) == DragDropEffects.None, "损坏的 Shell 数据未拒绝。");
            Require(!interactions.Handle(new(DockIntentKind.Open, "desktop-ffffffffffffffff")), "打开未登记入口未拒绝。");
            var launched = fake.Opened.Count;
            var rejected = false;
            try { await controller.ExecuteAsync(new("", [new("open_dock_item", Target: id), new("configure_dock", Items: ["desktop-ffffffffffffffff"])]), controller.Snapshot.Revision); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected && fake.Opened.Count == launched, "完整计划预检没有阻止前序外部启动。");
            looks.SaveTemplate("固定入口验收", controller.Snapshot, new(0, 0, 1920, 1040), CancellationToken.None);
            looks.ValidatePlan(new("", [new("apply_template", Target: "固定入口验收")]));
            var restarted = new DockEntries(Path.Combine(output, "data"), [fixtureRoot]);
            Require(restarted.Snapshot.SequenceEqual(entries.Snapshot) && new LookStore(Path.Combine(output, "data")).Load().Dock.Items.SequenceEqual(before), "重启后固定入口或顺序丢失。");
            Require(!looks.DescribeConfiguration().Contains(fixtureRoot, StringComparison.OrdinalIgnoreCase), "模型摘要泄露了文件路径。");
            using (var schema = JsonDocument.Parse(PlanSchema.Create(entries.Ids())))
            {
                var ids = schema.RootElement.GetProperty("properties").GetProperty("actions").GetProperty("items").GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("enum").EnumerateArray().Select(value => value.GetString());
                Require(ids.Contains(id), "模型 schema 没有包含固定入口。");
            }
            var ai = await main.RunRequestAsync("打开底栏里的验收笔记，不调整其他任何东西。");
            Require(ai.Report?.Success == true && ai.Plan?.Actions is [{ Kind: "open_dock_item" } action] && action.Target == id && fake.Opened.Last() == id, "真实 AI 没有按名称打开固定入口。");
            Require(!main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties, "真实 AI 结束后动画未停止。");
            Require(!Directory.EnumerateDirectories(Path.Combine(output, "data", "ai-jobs")).Any(), "真实 AI 请求目录没有清理。");
            Require(!dock.Window!.FinishDrag(id, true, true, DragDropEffects.None) && looks.Snapshot.Dock.Items.Contains(id), "取消拖动移除了入口。");
            Require(!dock.Window!.FinishDrag(id, false, false, DragDropEffects.None) && looks.Snapshot.Dock.Items.Contains(id), "在栏内松手移除了入口。");
            Require(dock.Window!.FinishDrag(id, false, true, DragDropEffects.None) && !looks.Snapshot.Dock.Items.Contains(id), "拖出底栏没有移除入口。");
            var parent = DesktopLayer.GetParent(new WindowInteropHelper(dock.Window!).Handle);
            foreach (var item in looks.Snapshot.Dock.Items) Require(interactions.Handle(new(DockIntentKind.Remove, item)), "移除剩余入口失败。");
            Require(dock.Window is null && !looks.Snapshot.Dock.Enabled && looks.Snapshot.Dock.Items.Length == 0 && !IsWindow(parent), "空底栏没有关闭或原生容器未释放。");
            looks.Configure(new("configure_dock", Enabled: true), CancellationToken.None); await Ready();
            Require(looks.Snapshot.Dock.Items.SequenceEqual(DockSettings.Initial.Items), "空底栏无法通过 AI 配置重新显示。");
            Require(File.ReadAllBytes(file).SequenceEqual(original) && Directory.Exists(folder) && entries.Contains(id), "固定/移除影响了原桌面文件或个人模板入口。");
            Capture(dock.Window!, Path.Combine(output, "restored-icons-only.png"));
            Save(output, "dock-interaction.json", new { passed = true, real_ai = true, launch_adapter = "recording fixture", button_click_routes_to_launcher = true, failure_inside_input = true, file_and_shell_drop = true, reorder = true, drag_out_unpins = true, escape_and_inside_release_preserve = true, registry_and_order_persisted = true, invalid_paths_and_unknown_ids_rejected = true, capacity_failure_rolled_back = true, busy_rejects_mutation = true, complete_plan_preflight = true, no_paths_in_model_summary = true, original_files_preserved = true, empty_dock_releases_container = true, enable_restores_defaults = true, native, ai.Plan, ai.Report, opened = fake.Opened, actual_mouse_and_ole_gestures = "awaiting user verification" });
            Application.Current.Shutdown(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    private static DataObject ShellData(string path)
    {
        IntPtr pidl = IntPtr.Zero;
        try
        {
            Marshal.ThrowExceptionForHR(SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _));
            var length = (int)ILGetSize(pidl); var bytes = new byte[14 + length];
            BitConverter.GetBytes(1).CopyTo(bytes, 0); BitConverter.GetBytes(12).CopyTo(bytes, 4); BitConverter.GetBytes(14).CopyTo(bytes, 8);
            Marshal.Copy(pidl, bytes, 14, length);
            return new DataObject("Shell IDList Array", new MemoryStream(bytes));
        }
        finally { if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl); }
    }
    private static void Capture(DockWindow window, string path)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render((Visual)window.Content); var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        Require(pixels[3] == 0 && Enumerable.Range(0, pixels.Length / 4).Any(index => pixels[index * 4 + 3] > 0), "底栏内容预览不是图标与透明空隙。");
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(path); encoder.Save(stream);
    }
    private static void Require(bool condition, string error) { if (!condition) throw new InvalidOperationException(error); }
    private static void Save(string output, string name, object value) => File.WriteAllText(Path.Combine(output, name), JsonSerializer.Serialize(value, JsonData.Options));
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index))) yield return child;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHParseDisplayName(string name, IntPtr bind, out IntPtr pidl, uint attributes, out uint result);
    [DllImport("shell32.dll")] private static extern uint ILGetSize(IntPtr pidl);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
}
