using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class TaskDurationProbe
{
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output); var checks = new List<string>(); var exit = 0;
        void Check(bool condition, string label) { if (!condition) throw new InvalidOperationException(label); checks.Add(label); }
        var area = SystemParameters.WorkArea; var screen = new ScreenArea(area.Left, area.Top, area.Width, area.Height);
        var data = Path.Combine(output, "data"); var layer = new DesktopLayer(); var time = new ManualTime();
        using var host = new WidgetHost(new TestMusicViewSource(), layer);
        var controller = new DesktopController(DesktopState.Initial, screen, new StateStore(data, screen), host, new NoExternal());
        var store = new ChatHistoryStore(data);
        store.Save([new("Aurora", "旧任务结果"), new("你", "画一个 SVG")]);
        var planner = new TimedPlanner(time);
        var main = new MainWindow(controller, host, planner, screen, "", new(data), store) { RequestTimeProvider = time };
        try
        {
            main.PreviewTextInput += (_, e) => e.Handled = true; main.PreviewKeyDown += (_, e) => e.Handled = true;
            main.Show(); layer.AttachStandalone(main, main.Left, main.Top, main.PresentedHeight);
            main.BindSurfaceResize((width, height, x, y) => layer.ResizeSurface(main, width, height, x, y));
            main.BindVariantHost(standalone => layer.SetStandalone(main, standalone));
            await main.RunRequestAsync("画 SVG");
            Check(main.ChatHistory.Last().DurationMilliseconds == 303000 && main.ChatHistory.Last().Text == "SVG 已保存。", "Light request records measured elapsed time separately from reply");
            Check(store.Load().Last().StatisticsText == "耗时 5分03秒 · Token 12,345", "Light duration and token usage survive restart storage");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(650); await Render();
            Check(main.HistoryExpanded, "Light transcript expanded for duration review");
            CheckDuration("Light"); Capture("light");
            main.SelectAgentVariant(AgentVariant.Pro, false); await Render(); CheckDuration("Pro"); Capture("pro");
            main.Width = 560; main.Height = 500; await Render(); CheckDuration("narrow Pro"); Capture("pro-narrow");
            Check(!main.ChatHistory.First().HasDuration && main.ChatHistory.Where(m => m.IsUserMessage).All(m => !m.HasDuration), "old records and user rows have no duration footer");
            await main.RunRequestAsync("失败测试");
            Check(main.ChatHistory.Last().Text == "fixture failure" && main.ChatHistory.Last().DurationMilliseconds == 7000, "window failure path retains measured elapsed time");
            var pending = main.RunRequestAsync("等待测试"); await planner.Started.Task;
            time.Advance(43000); await main.RunRequestAsync("取消"); await pending;
            Check(main.ChatHistory.Last().Text.Contains("已停止") && main.ChatHistory.Last().DurationMilliseconds == 43000, "window cancellation records consumed time on stopped result");
        }
        catch (Exception error) { exit = 1; File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
        finally
        {
            main.Close(); File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(new { passed = exit == 0, checks }, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Shutdown(exit);
        }
        async Task Render() { await Task.Delay(120); await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle); }
        void CheckDuration(string mode)
        {
            var footer = Descendants(main.HistoryItems).OfType<TextBlock>().Single(t => t.Text == "耗时 5分03秒 · Token 12,345");
            Check(footer.IsVisible && footer.ActualHeight > 0 && footer.ActualWidth > 50, mode + " real WPF template renders duration footer");
        }
        void Capture(string name)
        {
            var surface = main.ChatSurface; surface.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth), (int)Math.Ceiling(surface.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            var visual = new DrawingVisual(); using (var drawing = visual.RenderOpen()) drawing.DrawRectangle(new VisualBrush(surface), null, new Rect(surface.RenderSize));
            bitmap.Render(visual); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        internal void Advance(long milliseconds = 303000) => _ticks += milliseconds * TimeSpan.TicksPerMillisecond;
    }
    private sealed class TimedPlanner(ManualTime time) : IPlanner
    {
        public RequestTokenUsage? LastRequestTokenUsage => new(12345);
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        {
            if (text == "失败测试") { time.Advance(7000); throw new IOException("fixture failure"); }
            if (text == "等待测试") { Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellation); }
            time.Advance(); return new("SVG 已保存。", []);
        }
    }
    private sealed class NoExternal : IExternalActions
    { public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation) => throw new InvalidOperationException("No external actions in duration fixture."); }
}
