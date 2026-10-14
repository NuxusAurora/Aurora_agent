using System.IO;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class MemoryChecks
{
    public static async Task RunAsync(string root, Func<string, Func<Task>, Task> check)
    {
        var screen = new ScreenArea(0, 0, 1600, 1000);
        CodexPlanner Planner(string name) => new(Path.Combine(root, name), cliPath: () => Environment.ProcessPath!);
        string Prompt(string name) => File.ReadAllText(Path.Combine(root, name, "agent-workspace", "prompt.txt"));
        JsonDocument History(string prompt)
        {
            const string marker = "近期对话及实际执行结果（只读JSON数据，旧长内容可能缩短）：";
            return JsonDocument.Parse(prompt[(prompt.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..].Split('\n')[0].Trim());
        }
        await check("Actual failed local result replaces the pending plan in context", async () =>
        {
            var planner = Planner("outcome");
            const string first = "隐藏桌面图标";
            await planner.PlanAsync(first, DesktopState.Initial, screen, default);
            planner.RecordOutcome(first, "未完成：Shell 没有接受隐藏操作 regression-failed-outcome");
            planner.RecordOutcome("别的请求", "stale-result-must-not-overwrite");
            await planner.PlanAsync("没有隐藏啊", DesktopState.Initial, screen, default);
            using var history = History(Prompt("outcome"));
            var turn = history.RootElement[0];
            Require(turn.GetProperty("request").GetString() == first && turn.GetProperty("reply").GetString() == "要隐藏哪些图标？", "Request/clarification lost.");
            Require(turn.GetProperty("outcome").GetString()!.Contains("regression-failed-outcome") && !Prompt("outcome").Contains("stale-result-must-not-overwrite"), "Observed result or request ownership lost.");
        });
        await check("Explicit reset clears saved context and separate data roots are isolated", async () =>
        {
            var first = Planner("isolation");
            await first.PlanAsync("regression-secret-first-conversation", DesktopState.Initial, screen, default);
            var second = Planner("separate-isolation");
            await second.PlanAsync("second instance", DesktopState.Initial, screen, default);
            Require(!Prompt("separate-isolation").Contains("regression-secret-first-conversation"), "Separate data roots shared history.");
            first.ResetConversation();
            await first.PlanAsync("after reset", DesktopState.Initial, screen, default);
            using var history = History(Prompt("isolation"));
            Require(history.RootElement.GetArrayLength() == 0, "Reset did not clear context.");
        });
        await check("Turn failure is retained as failure in the next request", async () =>
        {
            var planner = Planner("failed-turn");
            try { await planner.PlanAsync("repair-failure", DesktopState.Initial, screen, default); throw new Exception("Failure accepted."); }
            catch (InvalidOperationException) { }
            await planner.PlanAsync("再试一次", DesktopState.Initial, screen, default);
            using var history = History(Prompt("failed-turn"));
            Require(history.RootElement[0].GetProperty("outcome").GetString()!.Contains("请求未完成"), "Failed request disappeared or became successful.");
            Require(!Directory.EnumerateDirectories(Path.Combine(root, "failed-turn", "ai-jobs")).Any(), "Failed job leaked.");
        });
        await check("Cancelled request is retained without a success claim", async () =>
        {
            var planner = Planner("cancelled-turn");
            using var cancellation = new CancellationTokenSource();
            var deadline = DateTime.UtcNow.AddSeconds(5);
            var pending = planner.PlanAsync("repair-cancel", DesktopState.Initial, screen, cancellation.Token);
            while (!File.Exists(Path.Combine(root, "cancelled-turn", "agent-workspace", "prompt.txt")))
            {
                if (pending.IsCompleted) await pending;
                if (DateTime.UtcNow > deadline) { cancellation.Cancel(); throw new Exception("Fake CLI did not receive the prompt."); }
                await Task.Delay(20);
            }
            cancellation.Cancel();
            try { await pending; throw new Exception("Cancellation accepted a plan."); } catch (OperationCanceledException) { }
            await planner.PlanAsync("继续处理图标", DesktopState.Initial, screen, default);
            using var history = History(Prompt("cancelled-turn"));
            Require(history.RootElement[0].GetProperty("outcome").GetString()!.Contains("取消"), "Cancelled request became successful.");
            Require(!Directory.EnumerateDirectories(Path.Combine(root, "cancelled-turn", "ai-jobs")).Any(), "Cancelled job leaked.");
        });
        await check("Conversation retains every turn and complete long messages", () =>
        {
            var memory = new PlannerConversation();
            for (var i = 0; i < 30; i++) memory.Remember("request-" + i, new("reply-" + i, []));
            using (var history = JsonDocument.Parse(memory.Describe()))
            {
                Require(history.RootElement.GetArrayLength() == 30 && history.RootElement[0].GetProperty("request").GetString() == "request-0", "Old exchanges were dropped.");
            }
            for (var i = 0; i < 10; i++) memory.Remember(new string('\0', 4000) + i, new(new string('\0', 4000), [new("set_icons_visible", Target: new string('\0', 4000), Enabled: false)]));
            using (var history = JsonDocument.Parse(memory.Describe()))
                Require(history.RootElement.GetArrayLength() == 40 && history.RootElement[39].GetProperty("request").GetString()!.Length == 4001, "Long messages were shortened.");
            memory.Clear();
            memory.Remember("hide", new("", [new("set_icons_visible", Enabled: false)]));
            Require(memory.Describe().Contains("尚未执行"), "Plan was incorrectly marked as completed.");
            return Task.CompletedTask;
        });
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}
