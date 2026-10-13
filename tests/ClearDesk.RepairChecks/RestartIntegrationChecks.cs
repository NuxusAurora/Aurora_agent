using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class RestartIntegrationChecks
{
    public static Task RunAsync(string root, bool read) => VisibilityChecks.Sta(async () =>
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var work = SystemParameters.WorkArea;
        var screen = new ScreenArea(work.Left, work.Top, work.Width, work.Height);
        var data = Path.Combine(root, "data");
        using var music = new MusicSource(); var desktop = new DesktopLayer();
        using var host = new WidgetHost(music, desktop);
        var icons = new DesktopIconService(data, () => []);
        using var looks = new DesktopLookService(new LookStore(data), new QuietDock(), icons);
        var controller = new DesktopController(new(1, 0, []), screen, new StateStore(data, screen), host, new WindowsActions(music, icons, looks, new DisabledLauncher()));
        var planner = new CodexPlanner(data, icons.DescribeConfiguration, looks.DescribeConfiguration, requestTimeout: TimeSpan.FromMinutes(2));
        var window = new MainWindow(controller, host, planner, screen, "", history: new ChatHistoryStore(data));
        window.Show();
        desktop.Attach(window, screen.X + screen.Width - window.Width - 24, screen.Y + 60, 6, 16);
        window.BindInputPlacement((x, y, height) => desktop.ResizeAndPlace(window, x, y, height));
        bool original;
        using (var view = ShellDesktopIcons.Open()) original = view.ReadVisible();
        var initialHistory = window.ChatHistory.ToArray();
        try
        {
            if (read)
            {
                var previous = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "restart-write.json")));
                if (previous.RootElement.GetProperty("process_id").GetInt32() == Environment.ProcessId ||
                    initialHistory is not [{ Speaker: "你", Text: "隐藏桌面图标" }, { Speaker: "Aurora" }]) throw new Exception("Restart did not restore the previous process's full transcript.");
                window.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, window.MarkToggle));
                await Task.Delay(400); PersistenceChecks.Capture(window, Path.Combine(root, "real-restored-chat.png"));
            }
            var request = read ? "再显示出来" : "隐藏桌面图标";
            var (plan, report) = await window.RunRequestAsync(request);
            bool actual; using (var view = ShellDesktopIcons.Open()) actual = view.ReadVisible();
            if (plan?.Actions is not [{ Kind: "set_icons_visible" }] || plan.Actions[0].Enabled != read || report?.Success != true || actual != read)
                throw new Exception("Restart follow-up failed: " + JsonSerializer.Serialize(new { plan, report, actual }, JsonData.Options));
            window.Close();
            var restored = new ChatHistoryStore(data).Load();
            if (restored.Length != initialHistory.Length + 2 || !File.Exists(Path.Combine(data, "planner-context.json"))) throw new Exception("Close discarded the persisted records.");
            File.WriteAllText(Path.Combine(root, read ? "restart-read.json" : "restart-write.json"), JsonSerializer.Serialize(new
            { passed = true, process_id = Environment.ProcessId, separate_process_restart = read, restored_messages = initialHistory.Length, saved_messages = restored.Length, request, plan, report, actual_visible = actual }, JsonData.Options));
            Console.WriteLine("VERIFIED process=" + Environment.ProcessId + " restored=" + initialHistory.Length + " request=" + request + " visible=" + actual);
        }
        finally
        {
            await icons.SetVisibleAsync(original, default);
            if (window.IsVisible) window.Close();
            app.Shutdown();
        }
    });
    private sealed class QuietDock : IDockSurface { public void Apply(DockSettings settings) { } public void Dispose() { } }
    private sealed class DisabledLauncher : IDockLauncher { public string Open(string id) => throw new Exception("Restart test cannot open applications."); }
}
