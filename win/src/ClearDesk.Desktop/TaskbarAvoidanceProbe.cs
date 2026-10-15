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
    private sealed class Subscription(Action close) : IDisposable { public void Dispose() => close(); }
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
            Action? locationChanged = null;
            var subscriptions = 0; var disposedSubscriptions = 0;
            var desktop = new DesktopLayer(() => failRead ? throw new InvalidOperationException("模拟读取失败") : readReal ? WindowsTaskbar.VisibleBottomEdges() : readEnabled ? bars : [], changed =>
            {
                subscriptions++; locationChanged = changed;
                return new Subscription(() => { disposedSubscriptions++; locationChanged = null; });
            });
            widgets = new WidgetHost(new TestMusicViewSource(), desktop);
            var controller = new DesktopController(new(1, 0, []), screen, new StateStore(output, screen), widgets, new External());
            main = new MainWindow(controller, widgets, new InputProbe.Planner(), screen, "");
            main.Show();
            desktop.AttachStandalone(main, main.Left, main.Top, main.PresentedHeight, avoidTaskbar: true);
            main.BindSurfaceResize((width, height, x, y) => desktop.ResizeSurface(main, width, height, x, y));
            main.BindVariantHost(standalone => desktop.SetStandalone(main, standalone));
            main.BindProWindowSize(new WindowSizePreferences(Path.Combine(output, "data"), "pro-window"));
            main.BindInputReveal(height => desktop.Reveal(main, height));
            var input = main;
            dock = new DockHost(desktop, screen, _ => desktop.LayoutBounds(input) is { } r
                ? [new(r.X / VisualTreeHelper.GetDpi(input).DpiScaleX, r.Y / VisualTreeHelper.GetDpi(input).DpiScaleX, r.Width / VisualTreeHelper.GetDpi(input).DpiScaleX, r.Height / VisualTreeHelper.GetDpi(input).DpiScaleX)] : [], new DockIcons());
            var settings = new DockSettings(true, "light", 48, ["bilibili", "vscode"]);
            dock.Apply(settings); await dock.Ready;
            stationary = new Window { Title = "Aurora · 不参与避让的验收组件", Width = 100, Height = 60, Background = Brushes.White, ShowInTaskbar = false, ShowActivated = false };
            stationary.Show(); desktop.Attach(stationary, screen.X + 20, screen.Y + 20, 2, 8);
            await Task.Delay(160);
            IconRect Bounds(Window w) => desktop.SurfaceViewportBounds(w) ?? throw new InvalidOperationException("窗口不可见。");
            IconRect Native(Window w) => ShellDesktopIcons.Bounds(new WindowInteropHelper(w).Handle) ?? throw new InvalidOperationException("没有原生窗口。");
            var originalMain = Bounds(main); var originalDock = Bounds(dock.Window!);
            var originalNative = Native(main); var stationaryBounds = Bounds(stationary);
            var mainHandle = new WindowInteropHelper(main).Handle;
            var mainStyle = DesktopLayer.GetStyle(mainHandle, -16);
            Check(DesktopLayer.VerifyStandalone(main), "Light保留原生顶层任务栏窗口");
            var hostStyle = DesktopLayer.GetStyle(DesktopLayer.GetParent(mainHandle), -16);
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
            var hiddenTop = Math.Max(originalMain.Bottom, originalDock.Bottom) + (int)Math.Round(14 * scale);
            async Task<int[]> Motion(string phase, double from, double to)
            {
                var positions = new List<int> { Bounds(main).Y };
                var synchronized = true;
                var retained = true;
                var safe = true;
                var tracking = true;
                for (var i = 0; i <= 32; i++)
                {
                    // This curve belongs to the simulated Shell, not Aurora.
                    var progress = 0.5 - Math.Cos(Math.PI * i / 32) / 2;
                    var top = (int)Math.Round(hiddenTop + (bar.Y - hiddenTop) * (from + (to - from) * progress));
                    bars = [bar with { Y = top, Height = bar.Bottom - top }];
                    locationChanged?.Invoke();
                    var m = Bounds(main); var d = Bounds(dock.Window!); var n = Native(main);
                    positions.Add(m.Y);
                    safe &= bars.All(b => !m.Intersects(b) && !d.Intersects(b));
                    var expected = Math.Max(0, Math.Max(originalMain.Bottom, originalDock.Bottom) + (int)Math.Round(12 * scale) - top);
                    tracking &= Math.Abs(originalMain.Y - m.Y - expected) <= 1;
                    synchronized &= Math.Abs((originalMain.Y - m.Y) - (originalDock.Y - d.Y)) <= 1 && Bounds(dock.Window!.InputWindow) == d;
                    retained &= n.Width == originalNative.Width && n.Height == originalNative.Height && m.Height == originalMain.Height &&
                        DesktopLayer.GetStyle(mainHandle, -16) == mainStyle && DesktopLayer.GetStyle(DesktopLayer.GetParent(mainHandle), -16) == hostStyle &&
                        DesktopLayer.IsWindowVisible(mainHandle) && DesktopLayer.VerifyStandalone(main);
                    frames.Add(new { phase, sample = i, input = m, dock = d, dock_input = Bounds(dock.Window.InputWindow), native = n, taskbars = bars, expected_lift_pixels = expected });
                    if (i is 8 or 16 or 24) Frame(phase + "-" + i.ToString("D2"));
                    await Task.Delay(16);
                }
                Check(safe, phase + "全过程每帧均不与任务栏相交");
                Check(tracking, phase + "每帧紧随实际边界并保持12逻辑像素安全间距");
                Check(synchronized, phase + "逐帧输入条与底栏两层同步");
                Check(retained, phase + "逐帧保留尺寸、裁剪高度、可见样式和显示状态");
                Check(positions.Distinct().Count() >= 6, phase + "包含多个连续中间位置而非瞬移");
                return positions.ToArray();
            }
            Frame("baseline-overlap");
            readEnabled = true; desktop.RefreshTaskbarAvoidance();
            Check(!Bounds(main).Intersects(bar) && !Bounds(dock.Window).Intersects(bar), $"边界突变也立即避让而非播放滞后动画 main={Bounds(main)} dock={Bounds(dock.Window)} bar={bar} warning={desktop.TaskbarWarning}");
            bars = []; desktop.RefreshTaskbarAvoidance();
            var up = await Motion("moving-up", 0, 1);
            Check(up.Zip(up.Skip(1)).All(pair => pair.First >= pair.Second), "上移平滑单向到达目标");
            Check(!Bounds(main).Intersects(bar) && !Bounds(dock.Window).Intersects(bar), "监听发现任务栏后输入条和底栏均上移并留出间距");
            var lift = originalMain.Y - Bounds(main).Y;
            Check(lift > 0 && originalDock.Y - Bounds(dock.Window).Y == lift, "输入条与底栏按同一距离移动");
            Check(Bounds(dock.Window.InputWindow) == Bounds(dock.Window), "底栏命中层和图标层位置一致");
            var raisedNative = Native(main);
            desktop.ResizeSurface(main, main.Width, main.Height, originalNative.X / scale, originalNative.Y / scale);
            Check(Native(main) == raisedNative, "原生尺寸更新沿用避让偏移且不累计到锚点");
            Check(Bounds(stationary) == stationaryBounds, "其他组件位置保持");
            Check(Native(main).Width == originalNative.Width && Native(main).Height == originalNative.Height, "避让不缩放聊天原生窗口");
            Check(desktop.LayoutBounds(main) is null, "原生Light仍不参与桌面底栏占位");
            Check(subscriptions == 1, "三个容器共享一份位置事件订阅");
            Frame("raised-compact");
            var raisedBottom = Bounds(main).Bottom;
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle));
            await Task.Delay(500);
            Check(main.HistoryExpanded && Bounds(main).Bottom == raisedBottom && Bounds(main).Height > originalMain.Height, "上移后聊天向上展开且下沿固定");
            Check(Native(main).Width == originalNative.Width && Native(main).Height == originalNative.Height, "聊天展开保留原生尺寸");
            Check(DesktopLayer.VerifyStandalone(main), "聊天展开始终保留原生窗口");
            Frame("raised-expanded");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle)); await Task.Delay(500);
            dock.Apply(settings); await dock.Ready; await Task.Delay(100);
            Check(dock.Window!.Frame == originalFrame && Bounds(dock.Window).Y == originalDock.Y - lift, "底栏重绘不累计偏移或改变布局锚点");
            failRead = true; var failedBounds = Bounds(main); await Task.Delay(160);
            Check(desktop.TaskbarWarning is not null && Bounds(main) == failedBounds, "任务栏读取失败保留已知位置和诊断");
            failRead = false;
            var down = await Motion("moving-down", 1, 0);
            bars = []; desktop.RefreshTaskbarAvoidance();
            Check(down.Zip(down.Skip(1)).All(pair => pair.First <= pair.Second), "恢复平滑单向到达原位");
            Check(Bounds(main) == originalMain && Bounds(dock.Window) == originalDock && desktop.TaskbarWarning is null, "任务栏收起后精确恢复原位");
            Frame("restored");
            var midway = bar with { Y = (bar.Y + hiddenTop) / 2, Height = bar.Bottom - (bar.Y + hiddenTop) / 2 };
            bars = [midway]; locationChanged?.Invoke();
            var turningMain = Bounds(main); var turningDock = Bounds(dock.Window!);
            Check(turningMain.Y < originalMain.Y && turningMain.Y > originalMain.Y - lift, "反向测试从上移中间位置开始");
            dock.Apply(settings);
            Check(Bounds(dock.Window!) == turningDock && Bounds(dock.Window!.InputWindow) == turningDock && dock.Window.Frame == originalFrame,
                "移动途中底栏重绘沿用当前显示偏移且原始锚点不变");
            locationChanged?.Invoke();
            Check(Bounds(main) == turningMain && Bounds(dock.Window) == turningDock, "任务栏转向但边界不变时两个界面保持当前位置");
            await Motion("reversing-down", 0.5, 0);
            bars = []; desktop.RefreshTaskbarAvoidance();
            for (var i = 0; i < 6; i++) { bars = [bar]; locationChanged?.Invoke(); bars = []; locationChanged?.Invoke(); }
            Check(Bounds(main) == originalMain && Bounds(dock.Window) == originalDock, "连续出现收起没有累计位置漂移");
            bars = [bar]; locationChanged?.Invoke();
            Check(Bounds(main).Y == originalMain.Y - lift && Bounds(dock.Window).Y == originalDock.Y - lift, "系统直接显示完整任务栏时没有额外动画");
            bars = []; desktop.RefreshTaskbarAvoidance();
            Check(Bounds(main) == originalMain && Bounds(dock.Window) == originalDock, "系统直接隐藏任务栏时立即恢复");
            bars = [midway]; await Task.Delay(50);
            Check(!Bounds(main).Intersects(midway) && !Bounds(dock.Window).Intersects(midway), "无位置事件时逐帧采样仍发现边界并避让");
            bars = []; await Task.Delay(50);
            bars = [new(bar.X + bar.Width, bar.Y, bar.Width, bar.Height)]; await Task.Delay(160);
            Check(Bounds(main) == originalMain && Bounds(dock.Window) == originalDock, "另一显示器的任务栏不移动当前窗口");
            var shellEvents = 0;
            using (var realWatch = WindowsTaskbar.WatchLocations(() => { shellEvents++; locationChanged?.Invoke(); }))
            {
                readReal = true; await Task.Delay(500);
                Check(true, "真实 Shell 位置监听注册成功");
                if (Environment.GetEnvironmentVariable("AURORA_TASKBAR_LIVE_CHECK") == "1")
                {
                    var knownHandles = WindowsTaskbar.Handles();
                    File.WriteAllText(Path.Combine(output, "live-ready.json"), "{\"ready\":true}");
                    for (var i = 0; i < 3000; i++)
                    {
                        desktop.RefreshTaskbarAvoidance();
                        var edges = WindowsTaskbar.VisibleBottomEdges();
                        var handles = WindowsTaskbar.Handles();
                        foreach (var handle in knownHandles)
                            if (DesktopLayer.ClassName(handle) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" &&
                                WindowsTaskbar.ReadBottomEdge(handle) is { } knownEdge && !handles.Contains(handle))
                            {
                                File.WriteAllText(Path.Combine(output, "discovery-failure.json"), JsonSerializer.Serialize(new { handle = handle.ToInt64(), handles = handles.Select(h => h.ToInt64()).ToArray(), known_edge = knownEdge, edges, frames }, JsonData.Options));
                                throw new InvalidOperationException("可见任务栏丢失：直接读取已知 HWND 有边界，但发现路径未返回。");
                            }
                        var m = Bounds(main); var d = Bounds(dock.Window!);
                        Check(edges.All(edge => !m.Intersects(edge) && !d.Intersects(edge)), "真实 Shell 采样 " + i + " 无遮挡");
                        frames.Add(new { phase = "live-shell", sample = i, input = m, dock = d, taskbars = edges, taskbar_handles = handles.Select(handle => handle.ToInt64()).ToArray(), shell_events = shellEvents });
                        await Task.Delay(16);
                    }
                    Check(true, "开始/搜索期间仍发现可见任务栏，不把枚举遗漏当成隐藏");
                }
            }
            Check(true, "真实 Shell 位置监听正常释放");
            var shellEdges = WindowsTaskbar.VisibleBottomEdges();
            desktop.RefreshTaskbarAvoidance();
            Check(shellEdges.All(edge => !Bounds(main).Intersects(edge) && !Bounds(dock.Window).Intersects(edge)), "真实系统任务栏读取和原生避让通过");
            frames.Add(new { phase = "real-shell", input = Bounds(main), dock = Bounds(dock.Window), taskbars = shellEdges });
            readReal = false; bars = []; desktop.RefreshTaskbarAvoidance();
            main.SelectAgentVariant(AgentVariant.Pro, false);
            var proBounds = Native(main);
            bars = [bar]; locationChanged?.Invoke();
            Check(Native(main) == proBounds && DesktopLayer.VerifyStandalone(main), "Pro不随任务栏移动且保留原生窗口");
            main.SelectAgentVariant(AgentVariant.Light, false);
            await Task.Delay(100);
            Check(!Bounds(main).Intersects(bar) && DesktopLayer.VerifyStandalone(main), "返回Light立即恢复原生避让");
            bars = []; locationChanged?.Invoke();
            Check(Bounds(main) == originalMain, "模式切换后Light仍恢复原锚点");
            main.Hide(); bars = [bar]; locationChanged?.Invoke();
            Check(!DesktopLayer.IsWindowVisible(mainHandle), "任务栏移动不唤醒托盘隐藏窗口");
            bars = []; locationChanged?.Invoke(); main.Show();
            dock.Apply(settings with { Enabled = false });
            Check(!desktop.TaskbarWatchClean, "底栏关闭后输入条继续监听");
            dock.Apply(settings); await dock.Ready; bars = [bar]; desktop.RefreshTaskbarAvoidance(); await Task.Delay(400);
            Check(Bounds(dock.Window!.InputWindow) == Bounds(dock.Window) && !Bounds(dock.Window).Intersects(bar), "底栏重建立即加入避让并保持命中层同步");
            bars = [midway]; locationChanged?.Invoke();
            Check(Bounds(main).Y < originalMain.Y && Bounds(main).Y > originalMain.Y - lift, "关闭测试发生于任务栏中间位置");
            main.Close(); dock.Dispose(); stationary.Close(); widgets.Dispose();
            Check(desktop.TaskbarWatchClean && disposedSubscriptions == subscriptions && locationChanged is null, "最后一个受管窗口关闭后释放采样和位置事件订阅");
            await Task.Delay(120);
            Check(desktop.TaskbarWatchClean, "关闭后无迟到动画回调");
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
