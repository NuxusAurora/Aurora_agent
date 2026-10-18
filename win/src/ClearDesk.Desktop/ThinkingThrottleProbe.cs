using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class ThinkingThrottleProbe
{
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation) => throw new InvalidOperationException("No desktop mutation in throttle probe.");
    }
    private sealed class Planner : IPlanner
    {
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        { if (text != "立即完成") await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); return new("", []); }
    }
    internal static async Task RunAsync(string output)
    {
        AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport", true);
        Directory.CreateDirectory(output); var checks = new List<string>(); MainWindow? main = null; WidgetHost? host = null;
        void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
        void Capture(FrameworkElement element, string name)
        {
            element.UpdateLayout();
            BitmapSource bitmap;
            if (element == main?.ChatSurface) bitmap = main.CapturePanel();
            else
            {
                var visual = new DrawingVisual(); using (var drawing = visual.RenderOpen()) drawing.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
                var rendered = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * 2), (int)Math.Ceiling(element.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
                rendered.Render(visual); bitmap = rendered;
            }
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        try
        {
            var data = Path.Combine(output, "data"); var screen = new ScreenArea(0, 0, 1600, 1000);
            host = new(new TestMusicViewSource(), new DesktopLayer());
            main = new(new DesktopController(DesktopState.Initial, screen, new StateStore(data, screen), host, new External()), host, new Planner(), screen, "");
            Application.Current.MainWindow = main;
            var prefs = new ThinkingPreferences(data); prefs.Select(2); main.BindThinkingPreferences(prefs);
            main.BindProWindowSize(new(data, "pro-chat")); main.Show(); main.ProVariant.IsChecked = true; await Task.Delay(450);
            if (!main.Throttle.IsVisible) main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(500); main.UpdateLayout();
            Check(main.Throttle.IsVisible && main.Composer.IsAncestorOf(main.Throttle), "ship throttle is on the right inside the composer");
            var bounds = main.Throttle.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.Throttle.RenderSize));
            Check(bounds.Right <= main.Composer.ActualWidth && bounds.Bottom <= main.Composer.ActualHeight && bounds.Left > main.Composer.ActualWidth / 2, "Pro throttle fits within the right side without clipping");
            Check(Math.Abs(main.Throttle.Position - 2) < .01 && prefs.Gear == 2, "idle lever remains in the selected forward gear");
            Check(main.Throttle.FindName("Gear0") is null && !main.Throttle.ToolTip.ToString()!.Contains("P"), "the control has no P detent or parking state");
            Capture(main.ChatSurface, "pro-idle");
            main.Throttle.SelectGear(1); await Task.Delay(300);
            main.Throttle.BeginLeverDrag(96); main.Throttle.DragLeverTo(82);
            Check(prefs.Gear == 1 && main.Throttle.Position is > 1 and <= 1.16, "the real control holds against a tooth before the gear threshold");
            main.Throttle.DragLeverTo(78);
            Check(prefs.Gear == 2 && (!SystemParameters.ClientAreaAnimation || main.Throttle.Position < 1.2), "crossing the tooth publishes the next gear with a short seating stroke");
            var seatClock = System.Diagnostics.Stopwatch.StartNew(); var seatFrames = new List<object>();
            for (var frame = 0; frame < 14; frame++)
            {
                await Task.Delay(12); main.UpdateLayout();
                seatFrames.Add(new { milliseconds = seatClock.Elapsed.TotalMilliseconds, position = main.Throttle.Position, selected = prefs.Gear });
                if (frame is 1 or 3 or 9) Capture(main.Throttle, "engagement-" + frame);
            }
            File.WriteAllText(Path.Combine(output, "engagement-frames.json"), JsonSerializer.Serialize(seatFrames));
            main.Throttle.EndLeverDrag(78); await Task.Delay(100);
            Check(Math.Abs(main.Throttle.Position - 2) < .01 && !main.Throttle.IsAnimating, "release stays mechanically latched after the seating impulse");
            var running = main.RunRequestAsync("等待");
            Check(Math.Abs(main.Throttle.Position - 2) < .01 && prefs.Gear == 2 && main.IsThinking && main.ProStopGlyph.IsVisible, "task start retains the current gear and shows the stop control");
            main.Throttle.Focus();
            main.Throttle.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), 0, Key.End) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Check(prefs.Gear == 4 && main.Throttle.IsEnabled, "keyboard detents can select forward four during a task");
            await Task.Delay(1200);
            Check(Math.Abs(main.Throttle.Position - 4) < .01 && (!SystemParameters.ClientAreaAnimation || main.ThinkingSpinSpeed > 220), "forward four engages and drives a faster mark");
            Capture(main.ChatSurface, "pro-forward-four"); Capture(main.Throttle, "ship-throttle");
            main.Throttle.SelectGear(1); await Task.Delay(1300); var low = main.ThinkingSpinSpeed;
            Check(!SystemParameters.ClientAreaAnimation || low is > 40 and < 55, "forward one slows the mark after a smooth transition");
            main.Throttle.SelectGear(3); await Task.Delay(1000);
            main.ProSend.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await running; await Task.Delay(350);
            Check(Math.Abs(main.Throttle.Position - 3) < .01 && prefs.Gear == 3 && !main.Throttle.IsAnimating && !main.IsThinking && main.ThinkingSpinSpeed == 0, "stop retains the gear and stops mark rotation");
            Check(main.ProSendArrow.IsVisible && !main.ProStopGlyph.IsVisible && main.ProSend.ToolTip.ToString() == "发送", "the button immediately left of the throttle returns to its send arrow");
            Capture(main.Composer, "stopped-composer");
            var stoppedAngle = main.ThinkingRotation.Angle; await Task.Delay(150);
            Check(main.ThinkingRotation.Angle == stoppedAngle, "the stopped mark remains still");
            await main.RunRequestAsync("立即完成");
            Check(main.ProSendArrow.IsVisible && !main.IsThinking && prefs.Gear == 3 && Math.Abs(main.Throttle.Position - 3) < .01, "normal completion also restores the arrow without moving the lever");
            main.LightVariant.IsChecked = true; await Task.Delay(700); main.UpdateLayout();
            if (!main.Throttle.IsVisible) main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(500); main.UpdateLayout();
            bounds = main.Throttle.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.Throttle.RenderSize));
            Check(main.Throttle.IsVisible && bounds.Right <= main.Composer.ActualWidth && bounds.Bottom <= main.Composer.ActualHeight, "Light expanded composer also fits the throttle");
            Capture(main.ChatSurface, "light-idle");
            main.ProVariant.IsChecked = true; await Task.Delay(500);
            main.Width = 740; main.Height = 300; await Task.Delay(500); main.UpdateLayout();
            bounds = main.Throttle.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.Throttle.RenderSize));
            Check(bounds.Right <= main.Composer.ActualWidth && bounds.Bottom <= main.Composer.ActualHeight, "small Pro window preserves throttle bounds");
            Capture(main.ChatSurface, "pro-small");
            main.Close(); await Task.Delay(100);
            Check(!main.Throttle.IsAnimating && new ThinkingPreferences(data).Gear == 3, "closing releases render subscription and preserves the deliberate choice");
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
        finally { main?.Close(); host?.Dispose(); Application.Current.Shutdown(File.Exists(Path.Combine(output, "error.txt")) ? 1 : 0); }
    }
}
