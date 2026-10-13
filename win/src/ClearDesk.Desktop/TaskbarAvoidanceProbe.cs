using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit isolated acceptance entry. Does not change the system taskbar or
// inject user input, and never reads/writes the user's desktop configuration.
internal static class TaskbarAvoidanceProbe
{
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
            => throw new InvalidOperationException("验收不执行外部操作。");
    }

    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        MainWindow? main = null;
        DockHost? dock = null;
        WidgetHost? widgets = null;
        Window? stationary = null;
        var checks = new List<string>();
        var frames = new List<object>();
        void Check(bool passed, string message) { if (!passed) throw new InvalidOperationException(message); checks.Add(message); }
        try
        {
            var monitor = new IconRect(-1920, -100, 1920, 1080);
            Check(WindowsTaskbar.ClipBottomEdge(new(-1920, 978, 1920, 80), monitor, 1) is null, "隐藏激活条不触发避让");
            Check(WindowsTaskbar.ClipBottomEdge(new(-1920, 880, 1920, 100), monitor, 1) == new IconRect(-1920, 880, 1920, 100), "负坐标显示器保留可见任务栏边界");
            Check(WindowsTaskbar.ClipBottomEdge(new(-1920, 973, 1920, 100), monitor, 2) is null, "高 DPI 隐藏激活条不触发避让");
            Check(WindowsTaskbar.ClipBottomEdge(new(-1920, -100, 80, 1080), monitor, 1) is null, "侧边任务栏不被误认为底部任务栏");
            Check(WindowsTaskbar.ClipBottomEdge(new(0, 880, 1920, 100), monitor, 1) is null, "相邻显示器任务栏不产生错误交集");
            var work = SystemParameters.WorkArea;
            var screen = new ScreenArea(work.Left, work.Top, work.Width, work.Height);
            IconRect[] bars = [];
            var readEnabled = false;
            var failRead = false;
            var readReal = false;
            var desktop = new DesktopLayer(() => failRead ? throw new InvalidOperationException("模拟读取失败") : readReal ? WindowsTaskbar.VisibleBottomEdges() : readEnabled ? bars : []);
            widgets = new WidgetHost(new TestMusicViewSource(), desktop);
            var controller = new DesktopController(new(1, 0, []), screen, new StateStore(output, screen), widgets, new External());
            main = new MainWindow(controller, widgets, new InputProbe.Planner(), screen, "");
            main.Show();
            desktop.Attach(main, main.Left, main.Top, 6, 16, viewportHeight: main.PresentedHeight, avoidTaskbar: true);
            main.BindInputReveal(height => desktop.Reveal(main, height));
            var input = main;
            dock = new DockHost(desktop, screen, _ => desktop.LayoutBounds(input) is { } r
                ? [new(r.X / VisualTreeHelper.GetDpi(input).DpiScaleX, r.Y / VisualTreeHelper.GetDpi(input).DpiScaleX, r.Width / VisualTreeHelper.GetDpi(input).DpiScaleX, r.Height / VisualTreeHelper.GetDpi(input).DpiScaleX)] : [], new DockIcons());
            var settings = new DockSettings(true, "light", 48, ["bilibili", "vscode"]);
            dock.Apply(settings); await dock.Ready;
            stationary = new Window { Title = "Aurora · 不参与避让的验收组件", Width = 100, Height = 60, Background = Brushes.White, ShowInTaskbar = false, ShowActivated = false };
            stationary.Show(); desktop.Attach(stationary, screen.X + 20, screen.Y + 20, 2, 8);
            await Task.Delay(160);
            IconRect Bounds(Window w) => desktop.VisibleBounds(w) ?? throw new InvalidOperationException("窗口不可见。");
            IconRect Native(Window w) => ShellDesktopIcons.Bounds(new WindowInteropHelper(w).Handle) ?? throw new InvalidOperationException("没有原生窗口。");
            var originalMain = Bounds(main); var originalDock = Bounds(dock.Window!);
            var originalNative = Native(main); var stationaryBounds = Bounds(stationary);
            var originalFrame = dock.Window!.Frame;
            var scale = VisualTreeHelper.GetDpi(main).DpiScaleX;
            var bar = new IconRect((int)Math.Round(screen.X * scale), Math.Max(originalMain.Bottom, originalDock.Bottom) - (int)Math.Round(96 * scale), (int)Math.Round(screen.Width * scale), (int)Math.Round(120 * scale));
            bars = [bar]; await Task.Delay(160);
            Check(Bounds(main).Intersects(bar) && Bounds(dock.Window).Intersects(bar), "复现启动区域不更新时两个窗口被任务栏遮挡");
            void Frame(string phase)
            {
                var visible = Bounds(main);
                var d = Bounds(dock.Window!);
                frames.Add(new { phase, input = visible, dock = d, dock_input = Bounds(dock.Window!.InputWindow), native = Native(main), taskbars = bars });
                var visual = new DrawingVisual();
                using (var drawing = visual.RenderOpen())
                {
                    drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(220, 228, 237)), null, new Rect(0, 0, screen.Width, screen.Height));
                    drawing.DrawImage(main.CapturePanel(), new Rect((visible.X / scale) - screen.X, (visible.Y / scale) - screen.Y, visible.Width / scale, visible.Height / scale));
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dock.Window.ActualWidth), (int)Math.Ceiling(dock.Window.ActualHeight), 96, 96, PixelFormats.Pbgra32); bitmap.Render(dock.Window);
                    drawing.DrawImage(bitmap, new Rect(d.X / scale - screen.X, d.Y / scale - screen.Y, d.Width / scale, d.Height / scale));
                    foreach (var b in bars) drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(70, 75, 83)), null, new Rect(b.X / scale - screen.X, b.Y / scale - screen.Y, b.Width / scale, b.Height / scale));
                }
                var scene = new RenderTargetBitmap((int)Math.Ceiling(screen.Width), (int)Math.Ceiling(screen.Height), 96, 96, PixelFormats.Pbgra32); scene.Render(visual);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(scene));
                using var file = File.Create(Path.Combine(output, phase + ".png")); encoder.Save(file);
            }
            Frame("baseline-overlap");
            readEnabled = true; await Task.Delay(240);
            Check(!Bounds(main).Intersects(bar) && !Bounds(dock.Window).Intersects(bar), "监听发现任务栏后输入条和底栏均上移并留出间距");
            var lift = originalMain.Y - Bounds(main).Y;
            Check(lift > 0 && originalDock.Y - Bounds(dock.Window).Y == lift, "输入条与底栏按同一距离移动");
            Check(Bounds(dock.Window.InputWindow) == Bounds(dock.Window), "底栏命中层和图标层位置一致");
            Check(Bounds(stationary) == stationaryBounds, "其他组件位置保持");
            Check(Native(main).Width == originalNative.Width && Native(main).Height == originalNative.Height, "避让不缩放聊天原生窗口");
            Check(desktop.LayoutBounds(main) == originalMain, "底栏布局读原始锚点而非临时偏移");
            Frame("raised-compact");
            var raisedBottom = Bounds(main).Bottom;
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle));
            await Task.Delay(500);
            Check(main.HistoryExpanded && Bounds(main).Bottom == raisedBottom && Bounds(main).Height > originalMain.Height, "上移后聊天向上展开且下沿固定");
            Check(Native(main).Width == originalNative.Width && Native(main).Height == originalNative.Height, "聊天展开保留原生尺寸");
            Check(DesktopLayer.IsWindowVisible(DesktopLayer.GetParent(new WindowInteropHelper(main).Handle)), "聊天容器始终可见");
            Frame("raised-expanded");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle)); await Task.Delay(500);
            dock.Apply(settings); await dock.Ready; await Task.Delay(100);
            Check(dock.Window!.Frame == originalFrame && Bounds(dock.Window).Y == originalDock.Y - lift, "底栏重绘不累计偏移或改变布局锚点");
            failRead = true; var failedBounds = Bounds(main); await Task.Delay(160);
            Check(desktop.TaskbarWarning is not null && Bounds(main) == failedBounds, "任务栏读取失败保留已知位置和诊断");
            failRead = false; bars = []; await Task.Delay(240);
            Check(Bounds(main) == originalMain && Bounds(dock.Window) == originalDock && desktop.TaskbarWarning is null, "任务栏收起后精确恢复原位");
            Frame("restored");
            for (var i = 0; i < 6; i++) { bars = [bar]; await Task.Delay(100); bars = []; await Task.Delay(100); }
            Check(Bounds(main) == originalMain && Bounds(dock.Window) == originalDock, "连续出现收起没有累计位置漂移");
            bars = [new(bar.X + bar.Width, bar.Y, bar.Width, bar.Height)]; await Task.Delay(160);
            Check(Bounds(main) == originalMain && Bounds(dock.Window) == originalDock, "另一显示器的任务栏不移动当前窗口");
            readReal = true; await Task.Delay(240);
            var shellEdges = WindowsTaskbar.VisibleBottomEdges();
            desktop.RefreshTaskbarAvoidance();
            Check(shellEdges.All(edge => !Bounds(main).Intersects(edge) && !Bounds(dock.Window).Intersects(edge)), "真实系统任务栏读取和原生避让通过");
            frames.Add(new { phase = "real-shell", input = Bounds(main), dock = Bounds(dock.Window), taskbars = shellEdges });
            readReal = false; bars = []; desktop.RefreshTaskbarAvoidance();
            dock.Apply(settings with { Enabled = false });
            Check(!desktop.TaskbarWatchClean, "底栏关闭后输入条继续监听");
            dock.Apply(settings); await dock.Ready; bars = [bar]; await Task.Delay(160);
            Check(Bounds(dock.Window!.InputWindow) == Bounds(dock.Window) && !Bounds(dock.Window).Intersects(bar), "底栏重建立即加入避让并保持命中层同步");
            main.Close(); dock.Dispose(); stationary.Close(); widgets.Dispose();
            Check(desktop.TaskbarWatchClean, "最后一个受管窗口关闭后释放计时器");
            File.WriteAllText(Path.Combine(output, "taskbar-checks.json"), JsonSerializer.Serialize(new { passed = true, checks, frames, dpi_scale = scale, real_shell_edges = shellEdges, visual_note = "真实WPF内容和HWND坐标合成预览；图片任务栏为注入数据，另有真实Shell边界读回，未操作系统任务栏。" }, JsonData.Options));
            Application.Current.Shutdown();
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString());
            File.WriteAllText(Path.Combine(output, "partial-checks.json"), JsonSerializer.Serialize(checks));
            Application.Current.Shutdown(1);
        }
        finally { main?.Close(); dock?.Dispose(); stationary?.Close(); widgets?.Dispose(); }
    }
}
