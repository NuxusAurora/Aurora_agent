using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal static class DesktopOrganizationProbe
{
    private sealed class Surface : IDockSurface
    {
        internal bool FailNext;
        public void Apply(DockSettings settings) { if (FailNext) { FailNext = false; throw new IOException("fixture surface failure"); } }
        public void Dispose() { }
    }
    private sealed class External : IExternalActions
    { public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation) => throw new InvalidOperationException("Unexpected system action in report fixture."); }
    private sealed class Planner(string summary) : IPlanner
    {
        public string ToolExecutionSummary { get; private set; } = "";
        public Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (request == "整理桌面") { ToolExecutionSummary = ""; return Task.FromResult(new ActionPlan("想要什么风格？", [])); }
            ToolExecutionSummary = summary;
            if (request == "失败") throw new IOException("组件计划未执行。");
            return Task.FromResult(new ActionPlan("", [new("set_clock_count", Count: 1)]));
        }
    }
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output); var checks = new List<string>(); MainWindow? main = null; WidgetHost? host = null;
        uint? original = null; var exit = 0;
        void Check(bool value, string label) { if (!value) throw new InvalidOperationException(label); checks.Add(label); }
        async Task Reject(Func<Task> action, string label)
        { try { await action(); throw new Exception("Expected rejection: " + label); } catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or OperationCanceledException) { checks.Add(label); } }
        try
        {
            var now = DateTimeOffset.UtcNow;
            var bytes = new byte[72]; BitConverter.GetBytes(3u).CopyTo(bytes, 4); BitConverter.GetBytes(now.ToFileTime()).CopyTo(bytes, 60);
            Check(RecentApplications.Timestamp(bytes, 5) == now && RecentApplications.Timestamp(bytes, 4) is null && RecentApplications.Timestamp(new byte[72], 5) is null, "actual v5 record timestamp parser rejects unknown versions and never-used records");
            Check(RecentApplications.Rot13(RecentApplications.Rot13("C:\\Apps\\软件.exe")) == "C:\\Apps\\软件.exe", "ROT13 preserves Unicode path and reverses Windows record encoding");
            var a = new RecentApplication("Command", Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(Environment.SystemDirectory, "cmd.exe"), now);
            var b = new RecentApplication("Where", Path.Combine(Environment.SystemDirectory, "where.exe"), Path.Combine(Environment.SystemDirectory, "where.exe"), now.AddMinutes(-1));
            Check(RecentApplications.Select([a with { LastUsed = now.AddDays(-2) }, b, a]).SequenceEqual(new[] { a, b }), "software sorts by last launch and deduplicates executable identity");
            var real = await Task.Run(() => RecentApplications.Read(default));
            Check(real.Length <= 8 && real.Select(app => app.Application).Distinct(StringComparer.OrdinalIgnoreCase).Count() == real.Length && real.All(app => File.Exists(app.Target)), "real current-user history yields bounded distinct existing programs without guessing");
            File.WriteAllText(Path.Combine(output, "history.json"), JsonSerializer.Serialize(new { count = real.Length, source = "UserAssist", personal_names_exported = false }));
            var data = Path.Combine(output, "data"); var entries = new DockEntries(data);
            var surface = new Surface(); var icons = new DesktopIconService(data, () => []);
            using var looks = new DesktopLookService(new LookStore(data), surface, icons, entries.Contains, entries.Describe);
            var tools = new DesktopOrganizationTools(entries, looks, Application.Current.Dispatcher, read: _ => [a, b]);
            JsonElement Args(object value) => JsonSerializer.SerializeToElement(value);
            await Reject(() => tools.ExecuteAsync("pin_recent_apps", Args(new { count = 8, appearance = "light" }), default), "pin cannot guess candidates before observation");
            var observed = await tools.ExecuteAsync("read_recent_apps", Args(new { }), default);
            Check(!observed.Contains(Environment.SystemDirectory) && observed.Contains("last_used"), "model gets names and times but no executable path");
            Check(tools.Describe("pin_recent_apps", Args(new { count = 8 })).Contains(a.Target), "approval shows resolved local executable target");
            var pin = await tools.ExecuteAsync("pin_recent_apps", Args(new { count = 8, appearance = "dark" }), default);
            Check(looks.Snapshot.Dock.Items.Length == 2 && looks.Snapshot.Dock.Style == "dark" && pin.Contains("true"), "actual dock persistence retains two observed apps rather than filling to eight");
            var restarted = new DockEntries(data);
            Check(restarted.LaunchTarget(looks.Snapshot.Dock.Items[0]) == a.Target && new LookStore(data).Load().Dock.Items.SequenceEqual(looks.Snapshot.Dock.Items), "recent dock identities and look survive independent reload");
            var c = new RecentApplication("Find", Path.Combine(Environment.SystemDirectory, "find.exe"), Path.Combine(Environment.SystemDirectory, "find.exe"), now);
            var failingTools = new DesktopOrganizationTools(entries, looks, Application.Current.Dispatcher, read: _ => [c]);
            await failingTools.ExecuteAsync("read_recent_apps", Args(new { }), default);
            surface.FailNext = true; var before = looks.Snapshot.Dock; var beforeEntries = entries.Snapshot;
            await Reject(() => failingTools.ExecuteAsync("pin_recent_apps", Args(new { count = 1, appearance = "light" }), default), "dock surface failure rejects transaction");
            Check(looks.Snapshot.Dock == before || looks.Snapshot.Dock.Items.SequenceEqual(before.Items) && looks.Snapshot.Dock.Style == before.Style, "failed recent dock mutation restores previous saved order and style");
            Check(entries.Snapshot.SequenceEqual(beforeEntries) && new DockEntries(data).Snapshot.SequenceEqual(beforeEntries), "failed dock transaction removes newly registered candidate from memory and disk");
            tools.Reset(); await Reject(() => tools.ExecuteAsync("pin_recent_apps", Args(new { count = 1, appearance = "light" }), default), "request cleanup prevents candidate reuse");
            original = TaskbarSettings.ReadState();
            await TaskbarSettings.SetAsync((original & 1) == 0, default);
            Check((TaskbarSettings.ReadState() & 1) != (original & 1), "real taskbar auto-hide changes and is verified by Shell readback");
            await TaskbarSettings.SetAsync((original & 1) != 0, default);
            Check(TaskbarSettings.ReadState() == original, "real taskbar original setting is restored after verification");
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            await Reject(() => TaskbarSettings.SetAsync((original & 1) == 0, cancelled.Token), "pre-cancelled taskbar mutation does not execute");
            Check(TaskbarSettings.ReadState() == original, "cancelled taskbar mutation preserves original state bits");
            var summary = ToolOutcomeSummary.Describe(new("p", "pin_recent_apps", "{}"), new("p", true, pin)) + "\n壁纸：已应用并经Windows读回确认。\n任务栏：自动隐藏已开启。";
            var screen = new ScreenArea(0, 0, 1280, 900); var desktop = new DesktopLayer(); host = new(new TestMusicViewSource(), desktop, data);
            main = new(new DesktopController(new(1, 0, []), screen, new StateStore(data, screen), host, new External()), host, new Planner(summary), screen, "");
            Application.Current.MainWindow = main; main.Show();
            await main.RunRequestAsync("整理桌面");
            Check(main.ChatHistory.Last().Text == "想要什么风格？" && host.Windows.Count == 0, "WPF clarification shows one concise style question without component mutation (fixture planner)");
            await main.RunRequestAsync("极简");
            var report = main.ChatHistory.Last().Text;
            Check(report.Contains("底栏") && report.Contains("任务栏") && report.Contains("壁纸") && report.Contains("时钟"), "final visible report combines tool evidence and actually executed component result");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle)); await Task.Delay(400);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(main.CapturePanel()));
            using (var file = File.Create(Path.Combine(output, "organization-report.png"))) png.Save(file);
            await main.RunRequestAsync("失败");
            Check(main.ChatHistory.Last().Text.Contains("底栏") && main.ChatHistory.Last().Text.Contains("组件计划未执行"), "later failure retains completed tool evidence in user-visible report");
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks, real_model = false, taskbar_restored = TaskbarSettings.ReadState() == original }, JsonData.Options));
        }
        catch (Exception error) { exit = 1; File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
        finally
        {
            if (original is { } state)
                try { await TaskbarSettings.SetAsync((state & 1) != 0, default); if (TaskbarSettings.ReadState() != state) throw new InvalidOperationException("原任务栏状态未恢复。"); }
                catch (Exception error) { exit = 1; File.WriteAllText(Path.Combine(output, "restore-error.txt"), error.ToString()); }
            main?.Close(); host?.Dispose(); Application.Current.Shutdown(exit);
        }
    }
}
