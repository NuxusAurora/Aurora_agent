using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class PersistenceChecks
{
    public static async Task RunAsync(string root, Func<string, Func<Task>, Task> check)
    {
        await check("A new planner restores the previous request and actual result", async () =>
        {
            var data = Path.Combine(root, "restart-context");
            var first = new CodexPlanner(data, cliPath: () => Environment.ProcessPath!);
            await first.PlanAsync("restart-marker 隐藏桌面图标", DesktopState.Initial, new(0, 0, 1600, 1000), default);
            first.RecordOutcome("restart-marker 隐藏桌面图标", "observed-marker 已读回隐藏");
            var restarted = new CodexPlanner(data, cliPath: () => Environment.ProcessPath!);
            await restarted.PlanAsync("再显示出来", DesktopState.Initial, new(0, 0, 1600, 1000), default);
            var prompt = File.ReadAllText(Path.Combine(data, "agent-workspace", "prompt.txt"));
            if (!prompt.Contains("restart-marker") || !prompt.Contains("observed-marker"))
                throw new Exception("Restart lost the previous request or observed result.");
        });
        await check("Full transcript survives reopen without shortening old messages", () =>
        {
            var data = Path.Combine(root, "full-history");
            var messages = Enumerable.Range(0, 40).Select(i => new ChatMessage(i % 2 == 0 ? "你" : "Aurora", i + " " + new string('长', 4000))).ToArray();
            var store = new ChatHistoryStore(data);
            Require(store.Save(messages), store.Warning);
            Require(new ChatHistoryStore(data).Load().SequenceEqual(messages), "Transcript was shortened or discarded.");
            Require(!Directory.EnumerateFiles(data, "*.tmp").Any(), "Atomic write leaked a temporary file.");
            return Task.CompletedTask;
        });
        await check("A crashed pending plan restores as an unknown result without replay", () =>
        {
            var data = Path.Combine(root, "interrupted");
            var first = new PlannerConversation(data);
            first.Begin("隐藏桌面图标 pending-marker");
            first.Remember("隐藏桌面图标 pending-marker", new("", [new("set_icons_visible", Enabled: false)]));
            using var restored = JsonDocument.Parse(new PlannerConversation(data).Describe());
            Require(restored.RootElement.GetArrayLength() == 1 && restored.RootElement[0].GetProperty("outcome").GetString()!.Contains("结果未确认"), "Interrupted plan was marked completed.");
            return Task.CompletedTask;
        });
        await check("Malformed and incompatible files recover a validated backup and preserve originals", () =>
        {
            foreach (var invalid in new[] { "{broken", "{\"version\":99,\"data\":[]}", "{\"version\":1,\"data\":[null]}" })
            {
                var data = Path.Combine(root, "bad-" + Guid.NewGuid().ToString("N"));
                var store = new ChatHistoryStore(data);
                store.Save([new("你", "previous-valid")]);
                store.Save([new("你", "latest-valid")]);
                var path = Path.Combine(data, "chat-history.json");
                File.WriteAllText(path, invalid);
                var reopened = new ChatHistoryStore(data);
                Require(reopened.Load() is [{ Text: "previous-valid" }] && reopened.Warning.Contains("备份"), "Backup was not validated/recovered.");
                Require(Directory.EnumerateFiles(data, "*.unreadable-*").Any(file => File.ReadAllText(file) == invalid), "Invalid original was overwritten.");
                Require(reopened.Save([new("你", "after-recovery")]), reopened.Warning);
            }
            return Task.CompletedTask;
        });
        await check("Unrecoverable context reports a warning and starts safely empty", () =>
        {
            var data = Path.Combine(root, "bad-context"); Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "planner-context.json"), "{broken");
            var memory = new PlannerConversation(data);
            Require(memory.Describe() == "[]" && memory.Warning.Contains("无法恢复"), "Bad context loaded or was silently lost.");
            return Task.CompletedTask;
        });
        await check("Locked writes leave the previous file intact and can retry", () =>
        {
            var data = Path.Combine(root, "locked"); var store = new ChatHistoryStore(data);
            store.Save([new("你", "saved")]);
            var path = Path.Combine(data, "chat-history.json");
            var before = File.ReadAllBytes(path);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Require(!store.Save([new("你", "next")]) && store.Warning.Contains("暂未保存"), "Write failure was hidden.");
                Require(before.SequenceEqual(File.ReadAllBytes(path)), "Failed write changed the saved file.");
            }
            Require(store.Save([new("你", "next")]) && store.Warning.Length == 0 && new ChatHistoryStore(data).Load() is [{ Text: "next" }], "Write did not recover.");
            Require(!Directory.EnumerateFiles(data, "*.tmp").Any(), "Failed write leaked temporary files.");
            return Task.CompletedTask;
        });
        await check("Saved context retains every turn after restart and explicit reset persists", () =>
        {
            var data = Path.Combine(root, "bounded"); var memory = new PlannerConversation(data);
            for (var i = 0; i < 30; i++) { memory.Remember("request-" + i, new("reply", [])); memory.RecordOutcome("request-" + i, "actual-result"); }
            var reopened = new PlannerConversation(data);
            using (var saved = JsonDocument.Parse(reopened.Describe())) Require(saved.RootElement.GetArrayLength() == 30 && saved.RootElement[0].GetProperty("request").GetString() == "request-0", "Restored context dropped old turns.");
            reopened.Clear();
            Require(new PlannerConversation(data).Describe() == "[]", "Explicit reset did not persist.");
            return Task.CompletedTask;
        });
        await check("Restored WPF chat keeps compact layout, full text and close cleanup", () => VisibilityChecks.Sta(async () =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var data = Path.Combine(root, "ui");
            using var music = new MusicSource(); var desktop = new DesktopLayer();
            using var host = new WidgetHost(music, desktop);
            var screen = new ScreenArea(0, 0, 1600, 1000);
            var controller = new DesktopController(new(1, 0, []), screen, new StateStore(data, screen), host, new NoExternal());
            var planner = new ReplyPlanner();
            var first = new MainWindow(controller, host, planner, screen, "", history: new ChatHistoryStore(data)); first.Show();
            await first.RunRequestAsync("请保存这句中文原话");
            var longText = string.Concat(Enumerable.Repeat("旧记录全文不应缩短。", 200));
            first.ShowExternalError(longText);
            var expected = first.ChatHistory.ToArray(); first.Close();
            var restarted = new MainWindow(controller, host, planner, screen, "", history: new ChatHistoryStore(data)); restarted.Show();
            Require(restarted.ChatHistory.SequenceEqual(expected) && restarted.PresentedHeight == 44 && !restarted.HistoryExpanded, "Restored UI lost text or expanded automatically.");
            restarted.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, restarted.MarkToggle));
            await Task.Delay(350); restarted.UpdateLayout();
            Require(restarted.HistoryPane.IsVisible && restarted.HistoryScroll.ScrollableHeight > 0 && restarted.ChatHistory[^1].Text == longText, "Restored messages are not scrollable/full.");
            restarted.Request.Text = new string('长', 50000);
            Require(restarted.Request.MaxLength == 0 && restarted.Request.Text.Length == 50000, "Native input imposed a character limit.");
            Capture(restarted, Path.Combine(root, "restored-chat.png"));
            restarted.Close();
            Require(planner.Resets == 0 && new ChatHistoryStore(data).Load().SequenceEqual(expected), "Close erased saved context/history.");
            app.Shutdown();
        }));
    }
    internal static void Capture(MainWindow window, string path)
    {
        window.UpdateLayout();
        var bitmap = window.CapturePanel();
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path); encoder.Save(output);
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private sealed class NoExternal : IExternalActions { public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation) => throw new Exception("Persistence test must not execute external actions."); }
    private sealed class ReplyPlanner : IPlanner
    {
        public int Resets;
        public void ResetConversation() => Resets++;
        public Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation) => Task.FromResult(new ActionPlan("这是重启后仍可查看的真实测试回复。", []));
    }
}
