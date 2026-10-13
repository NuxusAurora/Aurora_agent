using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class IntegrationChecks
{
    // Only this explicit mode changes the user's real icon visibility, ending hidden.
    public static Task RunAsync(string root) => VisibilityChecks.Sta(async () =>
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var work = SystemParameters.WorkArea;
        var screen = new ScreenArea(work.Left, work.Top, work.Width, work.Height);
        var data = Path.Combine(root, "data");
        var icons = new DesktopIconService(data, () => []);
        var before = icons.ReadScene();
        var originallyVisible = (before.FolderFlags & 0x1000) == 0;
        using var music = new MusicSource();
        var desktop = new DesktopLayer();
        using var host = new WidgetHost(music, desktop);
        using var looks = new DesktopLookService(new LookStore(data), new QuietDock(), icons);
        var external = new WindowsActions(music, icons, looks, new DisabledLauncher());
        var controller = new DesktopController(new(1, 0, []), screen, new StateStore(data, screen), host, external);
        var planner = new CodexPlanner(data, icons.DescribeConfiguration, looks.DescribeConfiguration, requestTimeout: TimeSpan.FromMinutes(2));
        var window = new MainWindow(controller, host, planner, screen, "");
        window.Show();
        // This independent test entrance uses the upper half of the desktop.
        desktop.Attach(window, screen.X + screen.Width - window.Width - 24, screen.Y + 60, 6, 16);
        window.BindInputPlacement((x, y, height) => desktop.ResizeAndPlace(window, x, y, height));
        var results = new List<object>();
        var passed = false;
        try
        {
            await icons.SetVisibleAsync(true, default);
            foreach (var (request, visible) in new[] { ("隐藏桌面图标", false), ("没有隐藏啊，右上角那些", false), ("再显示出来", true), ("隐藏", false) })
            {
                var (plan, report) = await window.RunRequestAsync(request);
                using var view = ShellDesktopIcons.Open();
                var actual = view.ReadVisible();
                var result = new { request, expected_visible = visible, actual_visible = actual, plan, report };
                results.Add(result);
                File.WriteAllText(Path.Combine(root, "real-conversation-icons.json"), JsonSerializer.Serialize(new { passed = false, results }, JsonData.Options));
                if (plan?.Actions is not [{ Kind: "set_icons_visible" }] || plan.Actions[0].Enabled != visible || report?.Success != true || actual != visible)
                    throw new InvalidOperationException("Real follow-up failed: " + request + "; " + JsonSerializer.Serialize(result, JsonData.Options));
                Console.WriteLine("VERIFIED " + request + " -> visible=" + actual);
            }
            var hidden = icons.ReadScene();
            if ((hidden.FolderFlags & 0x1000) == 0 || (hidden.FolderFlags & ~0x1000u) != (before.FolderFlags & ~0x1000u)) throw new InvalidOperationException("Final native state is not hidden or changed unrelated flags.");
            Capture(window, Path.Combine(root, "input-preview.png"));
            passed = true;
            File.WriteAllText(Path.Combine(root, "real-conversation-icons.json"), JsonSerializer.Serialize(new { passed, real_ai = true, real_window = true, real_shell = true, final_hidden = true, native_hidden_flags = hidden.FolderFlags, results }, JsonData.Options));
        }
        finally
        {
            if (!passed) await icons.SetVisibleAsync(originallyVisible, default);
            window.Close();
            app.Shutdown();
        }
    });
    private static void Capture(MainWindow window, string path)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render((Visual)window.Content);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path); encoder.Save(output);
    }
    private sealed class QuietDock : IDockSurface { public void Apply(DockSettings settings) { } public void Dispose() { } }
    private sealed class DisabledLauncher : IDockLauncher { public string Open(string id) => throw new InvalidOperationException("Integration check cannot open applications."); }
}
