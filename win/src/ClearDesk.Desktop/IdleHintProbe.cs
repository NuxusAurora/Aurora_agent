using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit isolated smoke entry; fake monotonic time, real WPF/native popup.
internal static class IdleHintProbe
{
    private sealed class Clock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        internal void Advance(TimeSpan duration) => _ticks += duration.Ticks;
    }
    private sealed class Planner : IPlanner
    {
        internal int Calls;
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        {
            Calls++;
            if (text == "等待") await Task.Delay(Timeout.InfiniteTimeSpan, cancellation);
            return new("验收回复", []);
        }
    }
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
            => throw new InvalidOperationException("空闲提示验收不执行外部操作。");
    }

    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        MainWindow? main = null;
        WidgetHost? widgets = null;
        var checks = new List<string>();
        void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
        try
        {
            var clock = new Clock(); var schedule = new IdleHintSchedule(clock);
            Check(schedule.Poll(true) is null, "startup does not immediately show advice");
            clock.Advance(IdleHintSchedule.IdleDelay - TimeSpan.FromTicks(1));
            Check(schedule.Poll(true) is null, "less than five minutes stays quiet");
            clock.Advance(TimeSpan.FromTicks(1));
            Check(schedule.Poll(true) == "新开对话更省 Token", "five minute boundary displays first hint");
            clock.Advance(IdleHintSchedule.DisplayDuration - TimeSpan.FromTicks(1));
            Check(schedule.Poll(true) is not null, "hint stays readable for twelve seconds");
            clock.Advance(TimeSpan.FromTicks(1));
            Check(schedule.Poll(true) is null, "twelve second boundary hides hint");
            clock.Advance(TimeSpan.FromDays(3));
            Check(schedule.Poll(true) is null, "uninterrupted idle never repeats advice");
            schedule.Activity(); clock.Advance(IdleHintSchedule.IdleDelay);
            Check(schedule.Poll(true) == "我可以创建全新小组件", "next idle rotates to component hint");
            schedule.Activity(); clock.Advance(IdleHintSchedule.IdleDelay);
            Check(schedule.Poll(true) == "小提示不会消耗 Token", "third idle rotates to free local hint");
            Check(schedule.Poll(false) is null, "unavailable state immediately clears current hint");
            clock.Advance(IdleHintSchedule.IdleDelay); schedule.Poll(false);
            Check(schedule.Poll(true) is null, "busy time does not count toward next idle");
            clock.Advance(IdleHintSchedule.IdleDelay);
            Check(schedule.Poll(true) == "新开对话更省 Token", "rotation wraps after three hints");
            Check(new IdleHintSchedule(clock).Poll(true) is null, "separate timing instance has independent state");

            var work = SystemParameters.WorkArea;
            var screen = new ScreenArea(work.Left, work.Top, work.Width, work.Height);
            var desktop = new DesktopLayer();
            widgets = new(new TestMusicViewSource(), desktop);
            var state = new DesktopState(1, 0, []);
            var controller = new DesktopController(state, screen, new StateStore(Path.Combine(output, "data"), screen), widgets, new External());
            var planner = new Planner();
            main = new(controller, widgets, planner, screen, "");
            Application.Current.MainWindow = main;
            main.Show();
            // Keep the independent preview outside Explorer's existing DPI/reparent path.
            // Advice owns no HWND resize or native region operation in either mode.
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            main.ResetIdleHintsClock(clock);
            var native = ShellDesktopIcons.Bounds(new WindowInteropHelper(main).Handle);
            var focused = Keyboard.FocusedElement;
            async Task Hint(string expected, string image)
            {
                clock.Advance(IdleHintSchedule.IdleDelay); main.RefreshIdleHint();
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                Check(main.IdleHintVisible && main.IdleHintView!.Text == expected, "real popup: " + expected);
                var bubble = main.IdleHintView!; bubble.UpdateLayout();
                var popup = (HwndSource)PresentationSource.FromVisual(bubble);
                var bounds = ShellDesktopIcons.Bounds(popup.Handle)!.Value;
                Check((DesktopLayer.GetStyle(popup.Handle, -20).ToInt64() & 8) == 0, "native hint is not topmost: " + image);
                Check(bounds.Bottom <= main.ChatSurface.PointToScreen(new Point()).Y, "native popup is above compact chat: " + image);
                Check(native == ShellDesktopIcons.Bounds(new WindowInteropHelper(main).Handle) && main.PresentedHeight == 44, "chat native dimensions remain unchanged: " + image);
                var panel = main.CapturePanel();
                var visual = new DrawingVisual();
                var height = (int)Math.Ceiling(bubble.ActualHeight + 16 + panel.Height);
                using (var drawing = visual.RenderOpen())
                {
                    drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(58, 70, 83)), null, new Rect(0, 0, 360, height));
                    drawing.DrawRectangle(new VisualBrush(bubble), null, new Rect(14, 0, bubble.ActualWidth, bubble.ActualHeight));
                    drawing.DrawImage(panel, new Rect(0, bubble.ActualHeight + 16, panel.Width, panel.Height));
                }
                var bitmap = new RenderTargetBitmap(360, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, image + ".png")); encoder.Save(file);
            }
            await Hint("新开对话更省 Token", "conversation");
            Check(Keyboard.FocusedElement == focused && planner.Calls == 0 && main.ChatHistory.Count == 0, "passive hint preserves focus and makes no planner/history calls");
            main.IdleHintView!.DismissButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!main.IdleHintVisible, "dismiss button hides immediately");
            await Hint("我可以创建全新小组件", "component");
            main.Request.Text = "草稿";
            Check(!main.IdleHintVisible, "typing immediately removes advice");
            clock.Advance(TimeSpan.FromHours(1)); main.RefreshIdleHint();
            Check(!main.IdleHintVisible && main.Request.Text == "草稿", "draft remains untouched and suppresses idle advice");
            main.Request.Clear();
            await Hint("小提示不会消耗 Token", "free");
            clock.Advance(IdleHintSchedule.DisplayDuration); main.RefreshIdleHint();
            Check(!main.IdleHintVisible, "real popup automatically hides after twelve seconds");
            clock.Advance(TimeSpan.FromHours(1)); main.RefreshIdleHint();
            Check(!main.IdleHintVisible, "real popup does not repeat during continuous idle");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400);
            clock.Advance(IdleHintSchedule.IdleDelay); main.RefreshIdleHint();
            Check(!main.IdleHintVisible && main.HistoryExpanded, "reading transcript suppresses hint");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400);
            main.RecordIdleHintActivity();
            await Hint("新开对话更省 Token", "again");
            var pending = main.RunRequestAsync("等待");
            Check(!main.IdleHintVisible && main.IsBusy, "programmatic request immediately hides advice");
            clock.Advance(TimeSpan.FromHours(1)); main.RefreshIdleHint();
            Check(!main.IdleHintVisible, "long running task suppresses hints");
            await main.RunRequestAsync("取消"); await pending;
            var history = main.ChatHistory.ToArray(); var calls = planner.Calls;
            main.RecordIdleHintActivity();
            var root = (Panel)main.Content;
            var priorityNotice = new Popup { PlacementTarget = main.ChatSurface, Child = new TextBlock { Text = "验收通知" } };
            root.Children.Add(priorityNotice);
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            priorityNotice.IsOpen = true;
            Check(priorityNotice.IsOpen, "priority notification fixture is open before sampling");
            clock.Advance(IdleHintSchedule.IdleDelay); main.RefreshIdleHint();
            Check(!main.IdleHintVisible, "existing notification keeps priority");
            priorityNotice.IsOpen = false; root.Children.Remove(priorityNotice);
            main.RecordIdleHintActivity();
            await Hint("我可以创建全新小组件", "after-task");
            Check(main.ChatHistory.SequenceEqual(history) && planner.Calls == calls && controller.Snapshot.Widgets.Length == 0, "hint leaves conversation, planner calls and component state unchanged");
            main.Hide(); Check(!main.IdleHintVisible, "hiding owner immediately closes hint");
            clock.Advance(TimeSpan.FromHours(1)); main.Show(); main.RefreshIdleHint();
            Check(!main.IdleHintVisible, "showing owner starts fresh idle delay");
            desktop.Attach(main, main.Left, main.Top, 6, 16, viewportHeight: main.PresentedHeight);
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            native = ShellDesktopIcons.Bounds(new WindowInteropHelper(main).Handle);
            Check(DesktopLayer.GetParent(new WindowInteropHelper(main).Handle) != IntPtr.Zero, "final compact hint uses actual Explorer desktop host");
            main.RecordIdleHintActivity();
            await Hint("小提示不会消耗 Token", "before-close");
            main.Close(); Check(main.IdleHintsClean, "close releases popup, clock, timer and input subscriptions");
            clock.Advance(TimeSpan.FromHours(1)); main.RefreshIdleHint();
            Check(main.IdleHintsClean && !main.IdleHintVisible, "late refresh cannot reopen a closed popup");
            File.WriteAllText(Path.Combine(output, "idle-hints.json"), JsonSerializer.Serialize(new { passed = true, checks = checks.Count, names = checks, idle_minutes = 5, visible_seconds = 12, local_only = true }, JsonData.Options));
            Application.Current.Shutdown();
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
        finally { main?.Close(); widgets?.Dispose(); }
    }
}
