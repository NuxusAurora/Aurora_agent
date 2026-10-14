using System.Diagnostics;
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

internal static class StartupMotionProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(IntPtr handle, IntPtr region);
    [DllImport("gdi32.dll")] private static extern int GetRgnBox(IntPtr region, out Rect bounds);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(IntPtr region, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);

    internal static async Task RunAsync(string output, MainWindow main, DesktopLayer desktop,
        DesktopController controller, WidgetHost host, ScreenArea screen)
    {
        Directory.CreateDirectory(output);
        File.Delete(Path.Combine(output, "error.txt"));
        var checks = new List<string>();
        var frames = new List<object>();
        try
        {
            void Check(bool valid, string name)
            { if (!valid) throw new InvalidOperationException(name); checks.Add(name); }
            async Task Render(MainWindow window, string? name = null)
            {
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                if (name is null) return;
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(window.CapturePanel()));
                using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
            }
            var data = Path.Combine(output, "greeting-data-" + Guid.NewGuid().ToString("N"));
            var preferences = new StartupGreetingPreferences(data);
            Check(preferences.Greeting("测试用户") == "欢迎，测试用户。", "first launch uses supplied login or nickname");
            Check(!File.Exists(Path.Combine(data, "startup-welcome.txt")), "reading greeting does not commit the marker");
            var transcript = main.ChatHistory.ToArray();
            var hwnd = new WindowInteropHelper(main).Handle;
            var native = ShellDesktopIcons.Bounds(hwnd)!.Value;
            var nativeHost = DesktopLayer.GetParent(hwnd);
            main.PrepareStartup(preferences, "测试用户");
            main.StartStartup(width => desktop.Reveal(main, main.PresentedHeight, width), true);
            Check(main.PresentedWidth == 44 && main.StartupSurface.Width == 32 && main.Request.Opacity == 0,
                "launch begins as a 32 pixel sphere with hidden input");
            await Render(main, "sphere");
            var previousWidth = main.PresentedWidth;
            var samples = 0;
            var timer = Stopwatch.StartNew();
            do
            {
                await Render(main, "frame-" + samples.ToString("D3"));
                var bounds = desktop.VisibleBounds(main)!.Value;
                var dpi = VisualTreeHelper.GetDpi(main).DpiScaleX;
                Check(ShellDesktopIcons.Bounds(hwnd) == native && ShellDesktopIcons.Bounds(nativeHost) == native,
                    "native window and container geometry stay fixed frame " + samples);
                Check(bounds.X + bounds.Width == native.X + native.Width && Math.Abs(bounds.Width - main.PresentedWidth * dpi) <= 1,
                    "visible bounds match right anchored viewport frame " + samples);
                Check(main.PresentedWidth >= previousWidth && main.PresentedHeight == 44,
                    "leftward reveal stays monotonic with fixed bottom frame " + samples);
                Check(Math.Abs(main.StartupSurface.Width + 12 - main.PresentedWidth) < .01,
                    "background block and rounded border follow revealed width frame " + samples);
                var region = CreateRectRgn(0, 0, 0, 0);
                try
                {
                    Check(GetWindowRgn(nativeHost, region) == 3, "native viewport is rounded frame " + samples);
                    GetRgnBox(region, out var clip);
                    var expectedLeft = native.Width - Math.Round(main.PresentedWidth * dpi) + Math.Round(6 * dpi);
                    Check(Math.Abs(clip.Left - expectedLeft) <= 1 && !PtInRegion(region, clip.Left - 1, (clip.Top + clip.Bottom) / 2)
                        && PtInRegion(region, (clip.Left + clip.Right) / 2, (clip.Top + clip.Bottom) / 2),
                        "native clip excludes unrevealed space frame " + samples);
                    frames.Add(new { elapsed_ms = timer.Elapsed.TotalMilliseconds, width = main.PresentedWidth,
                        angle = main.StartupRotation.Angle, translation = main.StartupTranslation.X,
                        clip_left = clip.Left, clip_right = clip.Right, native, visible = bounds });
                }
                finally { DeleteObject(region); }
                previousWidth = main.PresentedWidth;
                samples++;
                await Task.Delay(16);
            } while (main.IsStartupAnimating && samples < 100);
            await Render(main, "commander");
            Check(main.StartupMotionClean && main.PresentedWidth == 360 && main.WelcomeText.Visibility == Visibility.Visible
                && main.WelcomeText.Text == "欢迎，测试用户。", "startup completes upright with supplied user name");
            Check(main.ChatHistory.SequenceEqual(transcript), "welcome never enters chat history");
            var reloaded = new StartupGreetingPreferences(data);
            Check(reloaded.Greeting("测试用户") == "欢迎，测试用户。", "later launch uses saved account name");
            Check(reloaded.Greeting(null) == "欢迎，指挥官。", "later launch without a name keeps commander");
            Check(File.ReadAllText(Path.Combine(data, "startup-welcome.txt")).Trim() == "1"
                && !Directory.EnumerateFiles(data, "*.tmp").Any(), "atomic marker stores no name or temporary file");
            main.Request.Text = "开始"; await Render(main, "input");
            Check(main.WelcomeText.Visibility == Visibility.Collapsed && main.Request.Opacity == 1, "typing dismisses welcome immediately");
            main.Request.Clear(); await Render(main);
            Check(main.WelcomeText.Visibility == Visibility.Collapsed, "clearing input does not bring greeting back");

            MainWindow Create(string id, StartupGreetingPreferences store, AgentVariant variant = AgentVariant.Light)
            {
                var window = new MainWindow(controller, host, new InputProbe.Planner(), screen, "", history: new ChatHistoryStore(Path.Combine(output, id)));
                window.SelectAgentVariant(variant, false);
                window.PrepareStartup(store, "测试用户");
                window.Show();
                desktop.Attach(window, window.Left, window.Top, 6, 16, viewportHeight: 44);
                window.BindInputReveal(height => desktop.Reveal(window, height, window.PresentedWidth));
                return window;
            }
            var named = Create("named", reloaded, AgentVariant.Pro);
            named.StartStartup(width => desktop.Reveal(named, named.PresentedHeight, width), false);
            await Render(named, "named-pro");
            Check(named.StartupMotionClean && named.SelectedVariant == AgentVariant.Pro
                && named.WelcomeText.Text == "欢迎，测试用户。" && named.WelcomeText.Visibility == Visibility.Visible,
                "reduced motion completes immediately with pro and named welcome");
            named.ShowExternalError("测试错误"); await Render(named);
            Check(named.WelcomeText.Visibility == Visibility.Collapsed && named.FeedbackScroll.Opacity == 1,
                "new errors take precedence over greeting");
            named.Close();

            var interrupted = Create("interrupted", new());
            interrupted.StartStartup(width => desktop.Reveal(interrupted, interrupted.PresentedHeight, width), true);
            await Task.Delay(350);
            interrupted.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, interrupted.MarkToggle));
            await Task.Delay(420); await Render(interrupted, "interrupted-history");
            Check(interrupted.StartupMotionClean && interrupted.HistoryExpanded && interrupted.Request.Opacity == 1,
                "history click completes launch and preserves history interaction");
            await Task.Delay(800);
            Check(interrupted.StartupMotionClean && interrupted.WelcomeText.Visibility == Visibility.Collapsed,
                "old startup ticks cannot restore greeting after interaction");
            interrupted.Close();

            var active = Create("active-close", new());
            active.StartStartup(width => desktop.Reveal(active, active.PresentedHeight, width), true);
            await Task.Delay(350);
            Check(active.IsStartupAnimating && active.StartupRotation.Angle < 0, "close fixture has active startup rotation");
            active.Close(); await Task.Delay(150);
            Check(active.StartupMotionClean, "closing active animation removes timer and restores transforms");

            var hidden = Create("hidden", new());
            hidden.StartStartup(width => desktop.Reveal(hidden, hidden.PresentedHeight, width), true);
            hidden.Hide(); await Task.Delay(150);
            Check(hidden.StartupMotionClean, "hiding startup cleans motion without touching invisible host");
            hidden.Show(); await Render(hidden);
            Check(desktop.VisibleBounds(hidden)!.Value.Width == ShellDesktopIcons.Bounds(new WindowInteropHelper(hidden).Handle)!.Value.Width,
                "showing after interrupted launch restores full native viewport");
            hidden.Close();

            var blocked = Path.Combine(output, "not-a-directory"); File.WriteAllText(blocked, "fixture");
            var failing = new StartupGreetingPreferences(blocked);
            try { failing.MarkPresented(); throw new InvalidOperationException("storage failure was accepted"); }
            catch (IOException) { Check(failing.Greeting("测试用户") == "欢迎，测试用户。", "failed welcome marker commit does not change supplied display name"); }
            foreach (var invalid in new[] { 12d, 361, double.NaN })
            {
                try { desktop.Reveal(main, 44, invalid); throw new InvalidOperationException("invalid viewport accepted"); }
                catch (ArgumentOutOfRangeException) { Check(true, "invalid viewport rejected " + invalid); }
            }
            File.WriteAllText(Path.Combine(output, "startup.json"), JsonSerializer.Serialize(new { passed = true, checks = checks.Count, names = checks, frames }, JsonData.Options));
            main.Close();
        }
        catch (Exception error)
        { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
}
