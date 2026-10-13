using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit native acceptance mode. The launcher records requests and all state
// lives in the supplied test directory. Win+D and cursor are restored in finally.
internal static class DockHitProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyInput { public ushort Key, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct Input
    { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KeyInput Key; [FieldOffset(8)] public MouseInput Mouse; }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr window, out uint color, out byte alpha, out uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr destination, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    private static void WinD()
    {
        Input Key(ushort key, uint flags = 0) => new() { Type = 1, Key = new() { Key = key, Flags = flags } };
        Input[] inputs = [Key(0x5B), Key(0x44), Key(0x44, 2), Key(0x5B, 2)];
        Require(SendInput(4, inputs, Marshal.SizeOf<Input>()) == 4, "系统未接受桌面验收快捷键。");
    }
    private static void Mouse(uint flags)
    {
        Input[] inputs = [new() { Type = 0, Mouse = new() { Flags = flags } }];
        Require(SendInput(1, inputs, Marshal.SizeOf<Input>()) == 1, "系统未接受底栏鼠标验收。");
    }
    internal static async Task RunAsync(string output, DockHost dock, DesktopLookService looks, DockInteractionProbe.Launcher launcher)
    {
        Directory.CreateDirectory(output);
        var canary = new Window { Width = 240, Height = 100, Left = 40, Top = 40, Title = "Aurora · 底栏矩形验收", Content = "正在检查底栏矩形命中", ShowInTaskbar = true };
        var toggled = false; var samples = new List<object>(); var hits = 0;
        GetCursorPos(out var cursor);
        try
        {
            canary.Show(); canary.Activate(); await Task.Delay(250);
            WinD(); toggled = true;
            for (var wait = 0; wait < 30 && canary.WindowState != WindowState.Minimized; wait++) await Task.Delay(100);
            Require(canary.WindowState == WindowState.Minimized, "Win+D 未显示桌面，命中验收不能继续。");
            var mainNative = JsonSerializer.SerializeToElement(DesktopLayer.Verify(Application.Current.MainWindow));
            Require(!mainNative.GetProperty("transparent_background").GetBoolean(), "底栏命中层改变了主入口合成。");
            foreach (var size in new[] { 32, 48, 64 })
            {
                looks.Configure(new("configure_dock", Enabled: true, FontSize: size, Items: ["bilibili", "word", "vscode"]), CancellationToken.None);
                await dock.Ready;
                var window = dock.Window!; var input = window.InputWindow;
                await window.Dispatcher.InvokeAsync(() => { window.UpdateLayout(); input.UpdateLayout(); }, DispatcherPriority.Render);
                await Task.Delay(200);
                var handle = new WindowInteropHelper(input).Handle;
                _ = DesktopLayer.Verify(window);
                Require(GetLayeredWindowAttributes(DesktopLayer.GetParent(handle), out var color, out var alpha, out var flags) && alpha == 1 && color == DockWindow.TransparencyColor && flags == 3, "输入容器没有保持最小非零 alpha 及栏外透明。");
                Require((DesktopLayer.GetStyle(DesktopLayer.GetParent(new WindowInteropHelper(window).Handle), -20).ToInt64() & 0x20) != 0, "图标显示层拦截输入。");
                foreach (var button in Descendants(input).OfType<Button>())
                {
                    foreach (var x in new[] { 1.5, button.ActualWidth / 2, button.ActualWidth - 1.5 })
                    foreach (var y in new[] { 1.5, button.ActualHeight / 2, button.ActualHeight - 1.5 })
                    {
                        var screen = button.PointToScreen(new Point(x, y));
                        var native = new NativePoint { X = (int)Math.Round(screen.X), Y = (int)Math.Round(screen.Y) };
                        var hit = WindowFromPoint(native);
                        samples.Add(new { size, item = button.Tag, x, y, expected = handle.ToInt64(), actual = hit.ToInt64() });
                        Require(hit == handle, $"矩形空白处穿透：{button.Tag}，{size}px，({x},{y})。");
                        var element = input.InputHitTest(button.TranslatePoint(new Point(x, y), input)) as DependencyObject;
                        while (element is not null && element != button) element = VisualTreeHelper.GetParent(element);
                        Require(element == button, "原生矩形命中后没有路由到应用按钮。");
                        hits++;
                    }
                    var click = button.PointToScreen(new Point(2, 2));
                    SetCursorPos((int)Math.Round(click.X), (int)Math.Round(click.Y)); await Task.Delay(60);
                    Require(WindowFromPoint(new NativePoint { X = (int)Math.Round(click.X), Y = (int)Math.Round(click.Y) }) == handle, "点击前目标不是本测试输入层。");
                    GetCursorPos(out var actualCursor);
                    Require(actualCursor.X == (int)Math.Round(click.X) && actualCursor.Y == (int)Math.Round(click.Y), "鼠标被外部操作移动，本次点击验收停止。");
                    var opened = launcher.Opened.Count;
                    Mouse(2); Mouse(4);
                    for (var wait = 0; wait < 20 && launcher.Opened.Count == opened; wait++) await Task.Delay(50);
                    Require(launcher.Opened.Count == opened + 1, "矩形空白角落未接受真实鼠标点击。");
                    Require(launcher.Opened.Last() == (string)button.Tag, $"矩形按钮路由不一致：expected={button.Tag}, actual={launcher.Opened.Last()}。");
                }
                var margin = input.PointToScreen(new Point(2, input.ActualHeight / 2));
                Require(WindowFromPoint(new NativePoint { X = (int)margin.X, Y = (int)margin.Y }) != handle, "图标矩形以外仍拦截桌面。");
                Capture(window, Path.Combine(output, $"icons-{size}.png"));
                CaptureDesktop(window, Path.Combine(output, $"icons-{size}-desktop.png"));
                var buttons = Descendants(input).OfType<Button>().ToArray();
                var start = buttons[^1].PointToScreen(new Point(2, 2));
                var destination = buttons[0].PointToScreen(new Point(2, 2));
                SetCursorPos((int)start.X, (int)start.Y); await Task.Delay(60);
                Require(WindowFromPoint(new NativePoint { X = (int)start.X, Y = (int)start.Y }) == handle, "拖动起点不是本测试矩形。");
                Mouse(2); SetCursorPos((int)start.X - 15, (int)start.Y + 10); await Task.Delay(100);
                SetCursorPos((int)destination.X, (int)destination.Y); await Task.Delay(100);
                Require(WindowFromPoint(new NativePoint { X = (int)destination.X, Y = (int)destination.Y }) == handle, "拖动终点不是本测试矩形。");
                Mouse(4); await Task.Delay(120);
                Require(looks.Snapshot.Dock.Items[0] == "vscode", "从矩形空白角落发起的真实 OLE 排序失败。");
                Require(!window.FinishDrag("vscode", true, true, DragDropEffects.None), "Esc 取消移除了应用。");
                Require(!window.FinishDrag("vscode", false, false, DragDropEffects.None), "栏内松手移除了应用。");
            }
            var current = dock.Window!;
            var visualHost = DesktopLayer.GetParent(new WindowInteropHelper(current).Handle);
            var inputHost = DesktopLayer.GetParent(new WindowInteropHelper(current.InputWindow).Handle);
            Require(current.FinishDrag("vscode", false, true, DragDropEffects.None), "拖出未移除应用。");
            looks.Configure(new("configure_dock", Enabled: false), CancellationToken.None);
            Require(dock.Window is null && !NativeProbe.IsWindow(visualHost) && !NativeProbe.IsWindow(inputHost), "底栏关闭未清理显示/输入容器。");
            looks.Configure(new("configure_dock", Enabled: true), CancellationToken.None); await dock.Ready;
            dock.Dispose();
            Require(dock.Window is null, "DockHost 退出未清理底栏。");
            File.WriteAllText(Path.Combine(output, "dock-hit.json"), JsonSerializer.Serialize(new { passed = true, native_rectangular_samples = hits, sizes = new[] { 32, 48, 64 }, blank_centers_edges_corners = true, outside_margin_passes_through = true, real_mouse_clicks = 9, real_ole_reorders = 3, reorder_cancel_drag_out = true, both_containers_released = true, cancel_and_unpin = "production finish contract", samples }, JsonData.Options));
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString());
            File.WriteAllText(Path.Combine(output, "samples.json"), JsonSerializer.Serialize(samples, JsonData.Options));
            GetCursorPos(out var failedCursor);
            File.WriteAllText(Path.Combine(output, "failure-context.json"), JsonSerializer.Serialize(new { opened = launcher.Opened, mouse_x = failedCursor.X, mouse_y = failedCursor.Y, canary_state = canary.WindowState.ToString() }, JsonData.Options));
        }
        finally
        {
            Mouse(4);
            if (toggled) { WinD(); await Task.Delay(250); }
            canary.Close(); SetCursorPos(cursor.X, cursor.Y);
            Application.Current.Shutdown(File.Exists(Path.Combine(output, "error.txt")) ? 1 : 0);
        }
    }
    private static void Capture(DockWindow window, string path)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render((Visual)window.Content);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        Require(pixels[3] == 0, "图标预览出现背景板。");
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(path); encoder.Save(stream);
    }
    private static void CaptureDesktop(DockWindow window, string path)
    {
        var top = window.PointToScreen(new Point(0, 0));
        var bottom = window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight));
        var width = (int)Math.Round(bottom.X - top.X); var height = (int)Math.Round(bottom.Y - top.Y);
        var screen = GetDC(IntPtr.Zero); var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height); var previous = SelectObject(memory, bitmap);
        try
        {
            Require(screen != IntPtr.Zero && memory != IntPtr.Zero && bitmap != IntPtr.Zero && BitBlt(memory, 0, 0, width, height, screen, (int)Math.Round(top.X), (int)Math.Round(top.Y), 0x40CC0020), "无法截取实际底栏区域。");
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(source)); using var stream = File.Create(path); encoder.Save(stream);
        }
        finally { SelectObject(memory, previous); DeleteObject(bitmap); DeleteDC(memory); ReleaseDC(IntPtr.Zero, screen); }
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index))) yield return child;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
