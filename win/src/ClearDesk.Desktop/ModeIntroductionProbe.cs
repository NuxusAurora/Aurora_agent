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
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks));
            Application.Current.Shutdown(0);
        }
        catch (Exception error)
        { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); window?.Close(); Application.Current.Shutdown(1); }
    }
}
