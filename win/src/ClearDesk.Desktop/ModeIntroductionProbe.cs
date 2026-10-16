using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

internal static class ModeIntroductionProbe
{
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>();
        ModeIntroductionWindow? window = null;
        try
        {
            void Check(bool valid, string name)
            { if (!valid) throw new InvalidOperationException(name); checks.Add(name); }
            var root = Path.Combine(output, Guid.NewGuid().ToString("N"));
            var preferences = new ModeIntroductionPreferences(root);
            Check(!preferences.WasPresented, "new installation needs introduction");
            window = new ModeIntroductionWindow();
            window.ContentRendered += (_, _) => preferences.MarkPresented();
            window.Show();
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Check(preferences.WasPresented, "rendered introduction records presentation");
            Check(new ModeIntroductionPreferences(root).WasPresented, "next launch skips automatic introduction");
            Check(!new ModeIntroductionPreferences(root + "-other").WasPresented, "data roots are isolated");
            Check(!File.Exists(Path.Combine(root, "agent-variant.txt")), "presentation does not change mode");
            void Capture(string name)
            {
                var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(window);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
            }
            Capture("introduction");
            window.Width = 380; window.Height = 350;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Check(window.ContinueButton.IsVisible && window.ContinueButton.ActualHeight >= 32, "small window keeps action visible");
            Capture("introduction-small");
            window.ContinueButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(!window.IsVisible, "start button dismisses introduction");
            window = new ModeIntroductionWindow(); window.Show();
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Check(window.IsVisible, "manual introduction can reopen after presentation");
            window.Close(); window = null;
            var blocked = root + "-blocked"; File.WriteAllText(blocked, "fixture");
            try { new ModeIntroductionPreferences(blocked).MarkPresented(); throw new InvalidOperationException("expected storage failure"); }
            catch (IOException) { Check(!new ModeIntroductionPreferences(blocked).WasPresented, "failed storage does not claim presented"); }
            var area = SystemParameters.WorkArea;
            var screen = new ClearDesk.Core.ScreenArea(area.Left, area.Top, area.Width, area.Height);
            using var host = new WidgetHost(new TestMusicViewSource(), new DesktopLayer());
            var controller = new ClearDesk.Core.DesktopController(new(1, 0, []), screen, new StateStore(root, screen), host, new NoExternal());
            var main = new MainWindow(controller, host, new InputProbe.Planner(), screen, "");
            main.PrepareStartup(new StartupGreetingPreferences(root), "测试用户"); main.Show();
            main.StartStartup(_ => { }, true);
            var firstUse = new ModeIntroductionPreferences(root + "-first-use");
            var presented = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (_, _) =>
            {
                var intro = Application.Current.Windows.OfType<ModeIntroductionWindow>().SingleOrDefault();
                if (intro is null || !firstUse.WasPresented) return;
                presented++; intro.Close();
            };
            timer.Start();
            try
            {
                main.BindModeIntroduction(firstUse);
                Check(presented == 1 && main.StartupMotionClean, "first-use binding presents introduction and settles startup motion");
                main.BindModeIntroduction(new ModeIntroductionPreferences(root + "-first-use"));
                Check(presented == 1, "subsequent startup binding does not open a modal");
                main.MoreFunctionsMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single(item => item.Header?.ToString() == "Light / Pro 区别")
                    .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                Check(presented == 2 && main.SelectedVariant == AgentVariant.Light, "real menu reopens introduction without changing mode");
            }
            finally { timer.Stop(); main.Close(); }
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks));
            Application.Current.Shutdown(0);
        }
        catch (Exception error)
        { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); window?.Close(); Application.Current.Shutdown(1); }
    }
    private sealed class NoExternal : ClearDesk.Core.IExternalActions
    {
        public Task<string> ExecuteAsync(ClearDesk.Core.DesktopAction action, ClearDesk.Core.DesktopState state, ClearDesk.Core.ScreenArea screen, CancellationToken cancellation)
            => throw new InvalidOperationException("No desktop actions in introduction probe.");
    }
}
