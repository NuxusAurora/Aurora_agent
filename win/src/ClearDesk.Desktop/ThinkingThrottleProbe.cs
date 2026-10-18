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
            {
                var visual = new DrawingVisual(); using (var drawing = visual.RenderOpen()) drawing.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
                var rendered = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * 2), (int)Math.Ceiling(element.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
                rendered.Render(visual); bitmap = rendered;
            }
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        async Task WaitForSeat()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (main!.Throttle.IsAnimating && clock.ElapsedMilliseconds < 2000) await Task.Delay(20);
            if (main.Throttle.IsAnimating) throw new InvalidOperationException("The throttle did not finish seating within two seconds.");
            main.UpdateLayout();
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
            Check(main.Throttle.IsVisible && main.WorkspaceLayout.IsAncestorOf(main.Throttle) && !main.Composer.IsAncestorOf(main.Throttle), "Pro throttle occupies an independent right rail outside the composer");
            var bounds = main.Throttle.TransformToAncestor(main.WorkspaceLayout).TransformBounds(new Rect(main.Throttle.RenderSize));
            Check(bounds.Right <= main.WorkspaceLayout.ActualWidth && bounds.Bottom <= main.WorkspaceLayout.ActualHeight && bounds.Left > main.WorkspaceLayout.ActualWidth / 2
                && bounds.Top <= 5 && bounds.Bottom >= main.WorkspaceLayout.ActualHeight - 3, "the Pro throttle spans the available height on the right without clipping");
            var clientBounds = main.Throttle.TransformToAncestor(main.WindowClientArea).TransformBounds(new Rect(main.Throttle.RenderSize));
            Check(clientBounds.Top >= 0 && clientBounds.Bottom <= main.WindowClientArea.ActualHeight, "all four detents fit inside the actual window client area");
            Check(Math.Abs(main.Throttle.Position - 2) < .01 && prefs.Gear == 2, "idle lever remains in the selected forward gear");
            Check(main.Throttle.SoundReady && main.Throttle.EngagementCount == 0 && main.Throttle.SoundPlayCount == 0, "loading and restoring a gear preload audio without playing it");
            var expandedRailWidth = main.WorkspaceLayout.ColumnDefinitions[2].ActualWidth;
            var toggleBounds = main.ThrottleToggle.TransformToAncestor(main.WorkspaceLayout).TransformBounds(new Rect(main.ThrottleToggle.RenderSize));
            Check(main.ThrottleToggle.IsVisible && toggleBounds.Right < bounds.Left, "a small disclosure button sits to the left of the throttle");
            main.ThrottleToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100); main.UpdateLayout();
            Check(!main.Throttle.IsVisible && main.ThrottleToggle.IsVisible && !main.Throttle.SoundReady && prefs.Gear == 2
                && main.WorkspaceLayout.ColumnDefinitions[2].ActualWidth < expandedRailWidth - 95, "collapsing releases the full rail width and audio while retaining the gear and reveal button");
            Capture(main.ChatSurface, "pro-throttle-collapsed");
            main.ThrottleToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100); main.UpdateLayout();
            Check(main.Throttle.IsVisible && main.Throttle.SoundReady && main.Throttle.SelectedGear == 2
                && Math.Abs(main.WorkspaceLayout.ColumnDefinitions[2].ActualWidth - expandedRailWidth) < .1, "reopening restores the same held gear and rail width without playing a click");
            string[] displayNames = ["low", "medium", "high", "ultra"];
            var sceneRegions = new HashSet<Rect>(); var fillColors = new HashSet<Color>();
            var independentThrottle = new ThinkingThrottle();
            for (var gear = 1; gear <= 4; gear++)
            {
                main.Throttle.SelectGear(gear);
                await WaitForSeat();
                Check(!main.Throttle.IsAnimating, "the " + displayNames[gear - 1] + " handle finishes seating before checking its fixed fill ratio");
                var label = main.Throttle.CurrentGearLabel;
                var labelBounds = label.TransformToAncestor(main.Throttle).TransformBounds(new Rect(label.RenderSize));
                var gateBounds = main.Throttle.Gate.TransformToAncestor(main.Throttle).TransformBounds(new Rect(main.Throttle.Gate.RenderSize));
                Check(label.Text == displayNames[gear - 1] && labelBounds.Top >= 0 && labelBounds.Bottom < gateBounds.Top,
                    "the " + displayNames[gear - 1] + " readout stays above the full lever travel");
                var accent = ((SolidColorBrush)label.Foreground).Color;
                Check(accent == ((SolidColorBrush)main.Throttle.Gem.Fill).Color && accent == ((LinearGradientBrush)main.Throttle.TrackFill.Fill).GradientStops[1].Color,
                    "the " + displayNames[gear - 1] + " readout, fill and gemstone share one color");
                sceneRegions.Add(((ImageBrush)main.Throttle.LandscapeBackdrop.Background).Viewbox); fillColors.Add(accent);
                var fillTop = Canvas.GetTop(main.Throttle.TrackFill);
                Check(Math.Abs(main.Throttle.TrackFill.Height / (main.Throttle.TrackBottom - main.Throttle.TrackTop) - gear / 4d) < .001
                    && Math.Abs(fillTop + main.Throttle.TrackFill.Height - main.Throttle.TrackBottom) < .01,
                    $"the {displayNames[gear - 1]} fill rises from the bottom and leaves the upper rail empty (position={main.Throttle.Position:R}, fill={main.Throttle.TrackFill.Height:R}, rail={main.Throttle.TrackBottom - main.Throttle.TrackTop:R}, animating={main.Throttle.IsAnimating})");
                Check(Math.Abs(fillTop - main.Throttle.LeverTravel.Y - main.Throttle.Lever.Height * .272) < .01,
                    "the " + displayNames[gear - 1] + " fill stops at the moving gemstone");
                Capture(main.Throttle, "level-" + displayNames[gear - 1]);
            }
            Check(sceneRegions.Count == 4 && fillColors.Count == 4 && main.Throttle.FindName("Plate1") is null,
                "four distinct landscape backgrounds replace the left picture cards and use four gear colors");
            Check(main.Throttle.CurrentGearLabel.Text == "ultra" && ThinkingPreferences.EffortFor(prefs.Gear) == "max",
                "ultra remains the maximum effort contract with a full red rail");
            Check(independentThrottle.CurrentGearLabel.Text == "high"
                && ((ImageBrush)independentThrottle.LandscapeBackdrop.Background).Viewbox != ((ImageBrush)main.Throttle.LandscapeBackdrop.Background).Viewbox,
                "changing one throttle cannot change another instance's background");
            prefs.Select(2); main.Throttle.Synchronize(2, false); await Task.Delay(900);
            var engagementEvents = new List<object>();
            main.Throttle.GearEngaged += gear =>
            {
                var speed = main.IsThinking ? main.ThinkingSpinSpeed : main.GearFeedbackSpeed;
                Check(main.Throttle.SoundPlayCount == main.Throttle.EngagementCount, "each engagement submits exactly one successful native click playback");
                Check(!SystemParameters.ClientAreaAnimation || speed == ThinkingThrottle.DegreesPerSecond(gear), "the mark adopts the physical gear speed in the same engagement callback");
                var handleBounds = main.Throttle.Lever.TransformToAncestor(main.Throttle).TransformBounds(new Rect(main.Throttle.Lever.RenderSize));
                Check(handleBounds.Top >= 0 && handleBounds.Bottom <= main.Throttle.ActualHeight, "the full-height handle recoil stays inside its housing at either end");
                engagementEvents.Add(new { timestamp = System.Diagnostics.Stopwatch.GetTimestamp(), gear, position = main.Throttle.Position, running = main.IsThinking, speed, sounds = main.Throttle.SoundPlayCount });
            };
            File.WriteAllBytes(Path.Combine(output, "mechanical-click.wav"), MechanicalClickWave.Create());
            Check(main.Throttle.FindName("Gear0") is null && !main.Throttle.ToolTip.ToString()!.Contains("P"), "the control has no P detent or parking state");
            Capture(main.ChatSurface, "pro-idle");
            main.Throttle.SelectGear(1); await WaitForSeat();
            main.Throttle.BeginLeverDrag(main.Throttle.DetentY(4)); main.Throttle.EndLeverDrag(main.Throttle.DetentY(4));
            Check(prefs.Gear == 1, "tapping a distant gear label cannot bypass the mechanical gate");
            var clicksBeforePush = main.Throttle.SoundPlayCount;
            var startY = main.Throttle.DetentY(1); var pitch = main.Throttle.DetentSpacing; var pastTooth = startY - pitch * .51;
            main.Throttle.BeginLeverDrag(startY); main.Throttle.DragLeverTo(startY - pitch * .49);
            Check(main.Throttle.TrackFill.Height > (main.Throttle.TrackBottom - main.Throttle.TrackTop) / 4
                && main.Throttle.TrackFill.Height < (main.Throttle.TrackBottom - main.Throttle.TrackTop) / 2,
                "while pushing against a tooth the lower color follows physical travel before the next gear latches");
            Check(prefs.Gear == 1 && main.Throttle.Position is > 1 and <= 1.10 && main.Throttle.SoundPlayCount == clicksBeforePush, "travel below the midpoint retains the current detent and stays silent");
            main.Throttle.DragLeverTo(pastTooth);
            Check(prefs.Gear == 2 && (!SystemParameters.ClientAreaAnimation || main.Throttle.Position < 1.2), "crossing the tooth publishes the next gear with a short seating stroke");
            Check(!SystemParameters.ClientAreaAnimation || main.Throttle.SoundPlayCount == clicksBeforePush, "publishing the preference cannot trigger the click ahead of the visual impact");
            var seatClock = System.Diagnostics.Stopwatch.StartNew(); var seatFrames = new List<object>();
            for (var frame = 0; frame < 14; frame++)
            {
                await Task.Delay(12); main.UpdateLayout();
                seatFrames.Add(new { milliseconds = seatClock.Elapsed.TotalMilliseconds, position = main.Throttle.Position, selected = prefs.Gear, sounds = main.Throttle.SoundPlayCount, markAngle = main.GearFeedbackRotation.Angle, markSpeed = main.GearFeedbackSpeed });
                if (frame is 1 or 3 or 9) Capture(main.Throttle, "engagement-" + frame);
            }
            File.WriteAllText(Path.Combine(output, "engagement-frames.json"), JsonSerializer.Serialize(seatFrames));
            main.Throttle.EndLeverDrag(pastTooth); await WaitForSeat();
            Check(Math.Abs(main.Throttle.Position - 2) < .01 && !main.Throttle.IsAnimating, "release stays mechanically latched after the seating impulse");
            Check(main.Throttle.SoundPlayCount == clicksBeforePush + 1 && (!SystemParameters.ClientAreaAnimation || main.GearFeedbackSpeed == 90), "the idle mark turns at the new gear rate after one synchronized click");
            var pulseClock = System.Diagnostics.Stopwatch.StartNew();
            while (main.GearFeedbackSpeed != 0 && pulseClock.ElapsedMilliseconds < 5000) await Task.Delay(20);
            var idleAngle = main.GearFeedbackRotation.Angle; var idleClicks = main.Throttle.SoundPlayCount;
            main.Throttle.Synchronize(2, false); await Task.Delay(100);
            Check(main.GearFeedbackSpeed == 0 && main.GearFeedbackRotation.Angle == idleAngle && main.Throttle.SoundPlayCount == idleClicks, "an idle gear pulse stops and ordinary refresh stays silent and stationary");
            var running = main.RunRequestAsync("等待");
            Check(Math.Abs(main.Throttle.Position - 2) < .01 && prefs.Gear == 2 && main.IsThinking && main.ProStopGlyph.IsVisible, "task start retains the current gear and shows the stop control");
            main.Throttle.Focus();
            main.Throttle.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), 0, Key.End) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Check(prefs.Gear == 4 && main.Throttle.IsEnabled, "keyboard detents can select forward four during a task");
            await WaitForSeat(); await Task.Delay(1200);
            Check(Math.Abs(main.Throttle.Position - 4) < .01 && (!SystemParameters.ClientAreaAnimation || main.ThinkingSpinSpeed > 220), "forward four engages and drives a faster mark");
            Capture(main.ChatSurface, "pro-forward-four"); Capture(main.Throttle, "ship-throttle");
            main.Throttle.SelectGear(1); await WaitForSeat(); await Task.Delay(1300); var low = main.ThinkingSpinSpeed;
            Check(!SystemParameters.ClientAreaAnimation || low is > 40 and < 55, "forward one drives the mark at its engaged gear speed");
            main.Throttle.SelectGear(3); await WaitForSeat(); await Task.Delay(1000);
            main.ProSend.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await running; await Task.Delay(350);
            Check(Math.Abs(main.Throttle.Position - 3) < .01 && prefs.Gear == 3 && !main.Throttle.IsAnimating && !main.IsThinking && main.ThinkingSpinSpeed == 0, "stop retains the gear and stops mark rotation");
            Check(main.ProSendArrow.IsVisible && !main.ProStopGlyph.IsVisible && main.ProSend.ToolTip.ToString() == "发送", "the composer button returns to its send arrow");
            Capture(main.Composer, "stopped-composer");
            var stoppedAngle = main.ThinkingRotation.Angle; await Task.Delay(150);
            Check(main.ThinkingRotation.Angle == stoppedAngle, "the stopped mark remains still");
            await main.RunRequestAsync("立即完成");
            Check(main.ProSendArrow.IsVisible && !main.IsThinking && prefs.Gear == 3 && Math.Abs(main.Throttle.Position - 3) < .01, "normal completion also restores the arrow without moving the lever");
            main.LightVariant.IsChecked = true; await Task.Delay(700); main.UpdateLayout();
            if (!main.Throttle.IsVisible) main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(500); main.UpdateLayout();
            Check(!main.Throttle.IsVisible && main.WorkspaceLayout.ColumnDefinitions[2].ActualWidth == 0 && !main.Throttle.SoundReady && prefs.Gear == 3, "Light hides the throttle, releases its sound and reserves no rail width");
            Capture(main.ChatSurface, "light-idle");
            main.ProVariant.IsChecked = true; await Task.Delay(500);
            main.Width = 740; main.Height = 300; await Task.Delay(500); main.UpdateLayout();
            bounds = main.Throttle.TransformToAncestor(main.WorkspaceLayout).TransformBounds(new Rect(main.Throttle.RenderSize));
            Check(main.Throttle.IsVisible && main.Throttle.SoundReady && bounds.Right <= main.WorkspaceLayout.ActualWidth && bounds.Bottom <= main.WorkspaceLayout.ActualHeight
                && Math.Abs(main.Throttle.ActualHeight - main.WorkspaceLayout.ActualHeight + 6) < 1 && prefs.Gear == 3, "small Pro window restores the full-height rail, audio and held gear without clipping");
            var compactReadout = main.Throttle.CurrentGearLabel.TransformToAncestor(main.Throttle).TransformBounds(new Rect(main.Throttle.CurrentGearLabel.RenderSize));
            Check(compactReadout.Top >= 0 && compactReadout.Bottom < main.Throttle.Gate.TranslatePoint(new Point(), main.Throttle).Y
                && compactReadout.Right <= main.Throttle.ActualWidth, "the top readout stays legible inside a short Pro window");
            Capture(main.ChatSurface, "pro-small");
            main.Throttle.SelectGear(1); await WaitForSeat();
            var hitsBeforeClose = main.Throttle.EngagementCount;
            main.Throttle.BeginLeverDrag(main.Throttle.DetentY(1)); main.Throttle.DragLeverTo(main.Throttle.DetentY(4));
            Check(prefs.Gear == 4, "a full stroke reaches forward four within the visible rail without dragging beyond the screen edge");
            main.Throttle.EndLeverDrag(main.Throttle.DetentY(4)); main.Close(); await Task.Delay(100);
            Check(!main.Throttle.IsAnimating && !main.Throttle.SoundReady && main.GearFeedbackSpeed == 0 && new ThinkingPreferences(data).Gear == 4
                && (!SystemParameters.ClientAreaAnimation || main.Throttle.EngagementCount == hitsBeforeClose), "closing before impact cancels pending sound/rendering and preserves the saved choice");
            File.WriteAllText(Path.Combine(output, "engagement-events.json"), JsonSerializer.Serialize(engagementEvents, new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
        finally { main?.Close(); host?.Dispose(); Application.Current.Shutdown(File.Exists(Path.Combine(output, "error.txt")) ? 1 : 0); }
    }
}
