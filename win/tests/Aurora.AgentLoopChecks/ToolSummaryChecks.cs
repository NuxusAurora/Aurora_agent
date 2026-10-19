using System.Net;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class ToolSummaryChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var screen = new ScreenArea(0, 0, 1600, 1000);
        var shell = new LocalToolCall("shell", "run_shell", "{\"script\":\"Write-Output 'fixture'\",\"working_directory\":\".\"}");
        async Task<(string Reply, Runtime Runtime, GatewayPlanner Planner)> Run(string name, int rounds, bool fail = false, bool resume = false)
        {
            var data = Path.Combine(root, "tool-summary", name);
            if (resume)
            {
                var journal = new TaskJournal(data); journal.Start("原始终端任务");
                journal.Before(shell); journal.After(new(shell.Id, true, "saved-shell-output"), ""); journal.Set("paused");
            }
            using var http = new HttpClient(new Handler(rounds, shell));
            var runtime = new Runtime(fail);
            var planner = new GatewayPlanner(new(http, new("https://fixture.invalid/"), "fixture"), data, tools: runtime);
            try
            {
                var plan = await planner.PlanAsync(resume ? "继续任务" : "执行终端任务", DesktopState.Initial, screen, default);
                planner.ReportExecution(resume ? "继续任务" : "执行终端任务", true, plan.Reply);
                return (string.Join("\n", new[] { planner.ToolExecutionSummary, plan.Reply }.Where(t => t.Length > 0)), runtime, planner);
            }
            catch (InvalidOperationException error) when (fail)
            { return (error.Message, runtime, planner); }
        }

        var successful = await Run("success", 10);
        check(successful.Reply == "已完成验证", "ten successful shell commands leave the final chat reply free of generic tool status lines");
        check(successful.Runtime.Calls == 10 && successful.Planner.ToolExecutionSummary.Length == 0,
            "suppressing shell display summaries preserves every tool execution");
        check(File.ReadAllText(Path.Combine(root, "tool-summary", "success", "tasks", "checkpoints.json")).Contains("shell-output"),
            "successful shell output remains in the durable task record");

        var resumed = await Run("resume", 0, resume: true);
        check(resumed.Reply == "已完成验证" && resumed.Planner.ToolExecutionSummary.Length == 0 && resumed.Runtime.Calls == 0,
            "resuming a saved successful shell step neither appends its generic summary nor replays the command");

        var failed = await Run("failure", 2, fail: true);
        check(failed.Reply.Contains("fixture shell failed") && failed.Planner.ToolExecutionSummary.Contains("未完成（run_shell）"),
            "shell failure details remain visible in the final chat and tool failure summary");
        foreach (var kind in new string?[] { null, "command_failed", "denied", "timeout" })
            check(ToolOutcomeSummary.Describe(shell, new(shell.Id, false, "failure detail", FailureKind: kind)) == "未完成（run_shell）：failure detail",
                "shell failure summary is retained for " + (kind ?? "legacy failure"));
        check(ToolOutcomeSummary.Describe(new("taskbar", "set_taskbar_autohide", "{\"enabled\":true}"),
            new("taskbar", true, "{\"verified\":true,\"autohide\":true}")) == "任务栏：自动隐藏已开启。",
            "verified desktop outcome summaries remain available");
    }

    private sealed class Handler(int rounds, LocalToolCall shell) : HttpMessageHandler
    {
        private int _turn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var index = _turn++;
            var reply = index < rounds ? new GatewayReply(new("", []), 1, [shell with { Id = "shell" + index }])
                : new GatewayReply(new("已完成验证", []), 1, TaskComplete: true);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(reply, JsonData.Options)) });
        }
    }
    private sealed class Runtime(bool fail) : INativeLocalToolRuntime
    {
        internal int Calls;
        public Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation)
        {
            Calls++;
            return Task.FromResult(new LocalToolResult(call.Id, !(fail && Calls == 2), fail && Calls == 2 ? "fixture shell failed" : "shell-output"));
        }
        public Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation) => Task.FromResult<IAsyncDisposable>(new Scope());
        private sealed class Scope : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    }
}
