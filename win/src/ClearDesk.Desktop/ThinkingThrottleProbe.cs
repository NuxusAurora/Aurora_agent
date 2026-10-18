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
        { await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); return new("", []); }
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
            Check(main.Throttle.Position < .01 && prefs.Gear == 2, "idle view parks at P while preserving last choice");
            Capture(main.ChatSurface, "pro-idle");
            var running = main.RunRequestAsync("等待");
            Check(!SystemParameters.ClientAreaAnimation || main.Throttle.Position < .1, "startup lever does not teleport to a detent");
            await Task.Delay(150);
            Check(!SystemParameters.ClientAreaAnimation || main.Throttle.Position is > .1 and < 2, "lever crosses intermediate rendered positions with damping");
            await Task.Delay(1000);
            Check(Math.Abs(main.Throttle.Position - 2) < .01 && prefs.Gear == 2 && main.IsThinking, "task start restores the previous gear");
            main.Throttle.Focus();
            main.Throttle.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), 0, Key.End) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Check(prefs.Gear == 4 && main.Throttle.IsEnabled, "keyboard detents can select forward four during a task");
            await Task.Delay(1200);
            Check(Math.Abs(main.Throttle.Position - 4) < .01 && (!SystemParameters.ClientAreaAnimation || main.ThinkingSpinSpeed > 220), "forward four engages and drives a faster mark");
            Capture(main.ChatSurface, "pro-forward-four"); Capture(main.Throttle, "ship-throttle");
            main.Throttle.SelectGear(1); await Task.Delay(1300); var low = main.ThinkingSpinSpeed;
            Check(!SystemParameters.ClientAreaAnimation || low is > 40 and < 55, "forward one slows the mark after a smooth transition");
            main.Throttle.SelectGear(0); await Task.Delay(2600); var angle = main.ThinkingRotation.Angle; await Task.Delay(150);
            Check(!SystemParameters.ClientAreaAnimation || main.ThinkingSpinSpeed == 0 && Math.Abs(main.ThinkingRotation.Angle - angle) < .01, "P stops mark rotation while task remains active");
            main.Throttle.SelectGear(3); await Task.Delay(1000);
            await main.RunRequestAsync("取消"); await running; await Task.Delay(1000);
            Check(main.Throttle.Position < .01 && prefs.Gear == 3 && !main.Throttle.IsAnimating && !main.IsThinking && main.ThinkingSpinSpeed == 0, "cancel parks the lever and releases motion without forgetting selection");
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
