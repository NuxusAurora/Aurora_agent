using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit isolated probe. Uses WPF's text composition and command edit paths.
internal static class TypingMotionProbe
{
    internal static async Task RunAsync(string output, MainWindow main)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>();
        var frames = new List<object>();
        try
        {
            void Check(bool condition, string name)
            { if (!condition) throw new InvalidOperationException(name); checks.Add(name); }
            async Task Render(string? name = null)
            {
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                if (name is null) return;
                var bitmap = main.CapturePanel(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
            }
            void Type(string text)
            {
                main.Request.Focus();
                TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, main.Request, text));
            }
            async Task Settle()
            {
                for (var attempt = 0; !main.TypingMotionClean && attempt < 180; attempt++) await Task.Delay(20);
                Check(main.TypingMotionClean, "stop typing returns upright and removes timer");
            }
            async Task ObserveNaturalStop(string name)
            {
                var observed = Stopwatch.StartNew();
                var previousAngle = main.TypingRotation.Angle;
                var previousSpeed = main.TypingSpeed;
                var interval = main.SelectedVariant == AgentVariant.Pro ? 60 : 120;
                var forward = true; var slowing = true; var continuous = true;
                for (var i = 0; i < 130; i++)
                {
                    var angle = main.TypingRotation.Angle; var speed = main.TypingSpeed;
                    var step = (angle - previousAngle + 360 + interval / 2) % interval - interval / 2;
                    forward &= step >= -0.00001;
                    if (observed.Elapsed.TotalMilliseconds > 200) slowing &= speed <= previousSpeed + .001;
                    continuous &= !(previousSpeed == 0 && Math.Abs(step) > .0001 && !main.TypingMotionClean);
                    frames.Add(new { name, elapsed_ms = observed.Elapsed.TotalMilliseconds, angle, speed, step, previous_angle = previousAngle, focused = main.Request.IsKeyboardFocusWithin, clean = main.TypingMotionClean });
                    previousAngle = angle; previousSpeed = speed;
                    if (i is 0 or 9 or 25 or 50 or 75 or 100 or 125) await Render(name + "-" + i.ToString("D3"));
                    await Task.Delay(20);
                }
                await Settle();
                File.WriteAllText(Path.Combine(output, name + "-frames.json"), JsonSerializer.Serialize(new { forward, slowing, continuous, interval, frames }, JsonData.Options));
                Check(forward && slowing && continuous, name + " brakes forwards without pause, reverse or late acceleration");
            }
            await Render("idle");
            await ThinkingStopProbe.RunAsync(output, main);
            if (SystemParameters.ClientAreaAnimation)
            {
                foreach (var variant in new[] { AgentVariant.Light, AgentVariant.Pro })
                {
                    main.SelectAgentVariant(variant, false);
                    main.Request.Clear(); main.Request.Focus();
                    Type("连续发送"); await Task.Delay(100);
                    var angle = main.TypingRotation.Angle;
                    var speed = main.TypingSpeed;
                    Check(speed > 0 && angle > 0, variant + " has moving input before submit");
                    var pendingSubmit = main.RunRequestAsync("等待");
                    Check(Math.Abs(main.ThinkingRotation.Angle - angle) < .01 && main.TypingMotionClean,
                        variant + " submit transfers current pose without snapping upright");
                    var samples = new List<object>();
                    var clock = Stopwatch.StartNew(); var previousTime = 0d;
                    var previousAngle = main.ThinkingRotation.Angle;
                    var peak = 0d; var tailDistance = 0d; var tailTime = 0d;
                    for (var i = 0; i < 52; i++)
                    {
                        await Task.Delay(20);
                        var now = clock.Elapsed.TotalSeconds;
                        var current = main.ThinkingRotation.Angle;
                        var velocity = (current - previousAngle) / (now - previousTime);
                        Check(current >= previousAngle, variant + " submit continues forward frame " + i);
                        if (now < .4) peak = Math.Max(peak, velocity);
                        if (previousTime > .9) { tailDistance += current - previousAngle; tailTime += now - previousTime; }
                        samples.Add(new { seconds = now, angle = current, velocity });
                        previousAngle = current; previousTime = now;
                    }
                    // WPF's render clock and Task.Delay do not tick in lockstep;
                    // measure the tail over a window rather than one frame.
                    var tail = tailDistance / tailTime;
                    File.WriteAllText(Path.Combine(output, "submit-" + variant + ".json"),
                        JsonSerializer.Serialize(new { initial_speed = speed, peak, tail, samples }, JsonData.Options));
                    Check(peak > 0 && tail > 30 && main.ThinkingSpinSpeed is > 130 and < 180,
                        variant + " submit smoothly approaches the remembered forward-three speed");
                    await main.RunRequestAsync("取消"); await pendingSubmit;
                    Check(main.TypingMotionClean && !main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties,
                        variant + " cancel releases submission animation");
                }
            }
            main.Request.Focus();
            Check(main.Request.IsKeyboardFocusWithin, "actual desktop input owns keyboard focus");
            main.SelectAgentVariant(AgentVariant.Light, false);
            main.Request.Text = "assigned";
            await Task.Delay(80);
            Check(main.TypingMotionClean, "programmatic assignment does not trigger typing");
            main.Request.Clear();
            Type("你"); await Task.Delay(150);
            Check(main.Request.Text == "你", "WPF Chinese composition edits the real input");
            if (SystemParameters.ClientAreaAnimation)
            {
                Check(!main.TypingMotionClean && main.TypingRotation.Angle > 1, "Chinese input starts whole mark rotation");
                Check(main.ThinkingRotation.Angle == 0 && main.MessageRotation.Angle == 0 && main.CenterScale.ScaleX == 1, "typing owns only its whole mark transform");
                await Render("light-typing");
                for (var i = 0; i < 5; i++) { Type("a"); await Task.Delay(330); }
                var slow = main.TypingSpeed;
                for (var i = 0; i < 12; i++) { Type("b"); await Task.Delay(70); }
                var fast = main.TypingSpeed;
                Check(fast > slow * 1.6 && fast <= 600, "fast typing accelerates within web speed cap");
                await Render("fast-typing");
                await ObserveNaturalStop("light-stop");
                Check(main.TypingRotation.Angle == 0, "light returns to original upright triangle");
                Type("续"); await Task.Delay(900);
                var before = main.TypingRotation.Angle;
                Type("输"); var after = main.TypingRotation.Angle;
                Check(!main.TypingMotionClean && Math.Abs(after - before) < 1, "input during return continues from displayed angle");
                await Settle();
                main.Request.Focus();
                Check(main.Request.IsKeyboardFocusWithin, "native deletion input owns keyboard focus");
                main.Request.SelectAll();
                EditingCommands.Backspace.Execute(null, main.Request); await Task.Delay(100);
                File.WriteAllText(Path.Combine(output, "deletion.json"), JsonSerializer.Serialize(new { focus = main.Request.IsKeyboardFocusWithin, length = main.Request.Text.Length, motion_clean = main.TypingMotionClean }, JsonData.Options));
                Check(!main.TypingMotionClean && main.Request.Text.Length == 0, "native deletion triggers input motion");
                main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle));
                Check(main.TypingMotionClean, "history click takes priority");
                for (var attempt = 0; !main.MessageMotionClean && attempt < 100; attempt++) await Task.Delay(20);
                Check(main.MessageMotionClean, "history click finishes before typing resumes");
                Type("x"); await Task.Delay(80);
                main.SelectAgentVariant(AgentVariant.Pro, true);
                Check(main.TypingMotionClean && main.IsVariantTransitioning, "mode switch takes priority");
                Type("y"); await Task.Delay(80);
                Check(main.TypingMotionClean, "typing cannot overlay mode switch");
                await Task.Delay(900);
                Type("光"); await Task.Delay(120); await Render("pro-typing");
                Check(!main.TypingMotionClean, "pro mark also responds to typing");
                await ObserveNaturalStop("pro-stop");
                Check(main.TypingRotation.Angle == 0, "pro returns to original sun symmetry");
                Type("z"); await Task.Delay(80);
                main.ProVariant.Focus();
                Check(main.TypingMotionClean, "focus loss immediately releases timer");
                main.Request.Focus(); Type("q"); await Task.Delay(80);
                main.Request.IsReadOnly = true; await Task.Delay(80);
                Check(main.TypingMotionClean, "read only input stops motion");
                main.Request.IsReadOnly = false;
                Type("r"); await Task.Delay(80);
                main.Request.IsEnabled = false; await Task.Delay(80);
                Check(main.TypingMotionClean, "disabled input stops motion");
                main.Request.IsEnabled = true;
                main.Request.Focus(); Type("s"); await Task.Delay(80);
                main.Hide();
                Check(main.TypingMotionClean, "hidden window releases timer");
                main.Show(); main.Request.Focus(); Type("t"); await Task.Delay(80);
            }
            else Check(main.TypingMotionClean, "system reduced motion keeps mark stationary");
            var pending = main.RunRequestAsync("等待"); await Task.Delay(250);
            Check(main.TypingMotionClean && main.IsThinking, "submit hands control to thinking animation");
            Type("u"); await Task.Delay(100);
            Check(main.TypingMotionClean && main.IsThinking, "typing while busy cannot overlay request animation");
            await main.RunRequestAsync("取消"); await pending;
            Check(main.TypingMotionClean && !main.IsBusy && !main.IsThinking, "cancel cleans typing and request animation");
            main.Request.Focus(); Type("v"); await Task.Delay(100);
            await Render("before-close");
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "typing-close.json"), JsonSerializer.Serialize(new { passed = main.TypingMotionClean, typing_timer_released = main.TypingMotionClean }, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "typing-smoke.json"), JsonSerializer.Serialize(new { passed = true, count = checks.Count, system_animation = SystemParameters.ClientAreaAnimation, checks, frames,
                native = DesktopLayer.VerifyStandalone(main) ? (object)new { standalone = true, diagnostic = DesktopLayer.StandaloneDiagnostic(main) } : DesktopLayer.Verify(main) }, JsonData.Options));
            main.Close();
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString());
            Application.Current.Shutdown(1);
        }
    }
}
