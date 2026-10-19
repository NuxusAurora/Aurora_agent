using System.Net;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class ActivityProgressChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var reply = new GatewayReply(new("完成", []), 1, TaskComplete: true);
        var wire = Wire(reply);
        var activities = new List<string>();
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(wire)))
            await GatewayStreaming.ReadAsync(stream, activities.Add, default);
        check(activities.SequenceEqual(new[] { "正在等待模型回复…", "模型正在思考…", "模型正在生成回复…", "正在检查模型结果…" }),
            "stream deduplicates activity and cannot return to connecting after model work starts");
        var fresh = new List<string>();
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(wire)))
            await GatewayStreaming.ReadAsync(stream, fresh.Add, default);
        check(fresh.SequenceEqual(activities), "activity deduplication is isolated to each response stream");
        using (var stopped = new CancellationTokenSource())
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(wire)))
        {
            var count = 0;
            try
            {
                await GatewayStreaming.ReadAsync(stream, _ => { count++; stopped.Cancel(); }, stopped.Token);
                throw new Exception("Expected cancellation");
            }
            catch (OperationCanceledException) { check(count == 1, "cancelled stream cannot publish later activity"); }
        }

        using var http = new HttpClient(new Handler());
        var runtime = new Runtime();
        var planner = new GatewayPlanner(new(http, new("https://fixture.invalid/"), "fixture"),
            Path.Combine(root, "actual-activity"), () => AgentVariant.Light, tools: runtime);
        var progress = new List<string>();
        await planner.PlanAsync("读取文件", DesktopState.Initial, new(0, 0, 1600, 1000), default, progress.Add);
        check(planner.LastRequestTokenUsage == new RequestTokenUsage(3), "streaming sums tool, correction and final model token receipts exactly once");
        check(progress[0] == "正在等待模型回复…" && !progress.Any(value => value.Contains("正在连接模型")),
            "planner starts with a truthful wait instead of a connection or planning claim");
        check(progress.Count(value => value == "正在读取文件…") == 1 && runtime.Calls == 2,
            "consecutive reads keep one stable activity while both tools still execute");
        check(progress.Contains("正在等待模型处理工具结果…") && progress.Contains("正在等待模型修正方案…") &&
            progress.Count(value => value == "正在等待模型回复…") == 1,
            "tool continuation and correction preserve their specific wait despite legacy connecting events");
        check(progress.All(value => !value.Contains("PRIVATE") && !value.Contains("fixture.txt")) &&
            progress.Zip(progress.Skip(1)).All(pair => pair.First != pair.Second),
            "activity contains no model text or tool arguments and never repeats adjacent states");
        planner.ReportExecution("读取文件", true, "完成");
        var next = new List<string>();
        await planner.PlanAsync("另一个请求", DesktopState.Initial, new(0, 0, 1600, 1000), default, next.Add);
        check(planner.LastRequestTokenUsage == new RequestTokenUsage(1), "new gateway request resets the prior request's token count");
        check(next[0] == "正在等待模型回复…", "a new planner request starts without inherited continuation state");

        using var stageHttp = new HttpClient(new Handler());
        var stageProgress = new List<string>();
        var stageRuntime = new Runtime { ReportStages = true };
        var stagePlanner = new GatewayPlanner(new(stageHttp, new("https://fixture.invalid/"), "fixture"),
            Path.Combine(root, "approval-activity"), () => AgentVariant.Light, tools: stageRuntime);
        await stagePlanner.PlanAsync("读取文件", DesktopState.Initial, new(0, 0, 1600, 1000), default, stageProgress.Add);
        check(stageProgress.Contains("正在等待其他操作…") && stageProgress.Contains("正在检查操作…") && stageProgress.Contains("等待你确认操作…") &&
            stageProgress.IndexOf("等待你确认操作…") < stageProgress.LastIndexOf("正在读取文件…"),
            "planner forwards runtime approval waits and resumes the actual tool activity afterwards");
    }

    private static string Wire(GatewayReply reply)
    {
        var events = new[] { "connecting", "connecting", "thinking", "connecting", "thinking", "planning", "planning", "checking" }
            .Select(activity => new GatewayStreamEvent("progress", activity))
            .Append(new("result", Reply: reply));
        return string.Join("\n", events.Select(value => JsonSerializer.Serialize(value, GatewayStreaming.Options))) + "\n";
    }
    private sealed class Handler : HttpMessageHandler
    {
        private int _turn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var reply = _turn++ switch
            {
                0 => new GatewayReply(new("", []), 1, [new("read1", "read_file", "{\"path\":\"fixture.txt\"}"),
                    new("read2", "read_file", "{\"path\":\"fixture.txt\"}")]),
                1 => new GatewayReply(new("", []), 1, Correction: new("invalid_plan", new string('A', 64))),
                _ => new GatewayReply(new("完成", []), 1, TaskComplete: true)
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(Wire(reply), Encoding.UTF8, GatewayStreaming.MediaType) });
        }
    }
    private sealed class Runtime : INativeLocalToolRuntime
    {
        public int Calls;
        public bool ReportStages;
        public bool RecoverableErrorsAvailable => true;
        public Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation, Action<LocalToolStage>? progress)
        {
            if (ReportStages)
                foreach (var stage in new[] { LocalToolStage.Waiting, LocalToolStage.Preparing, LocalToolStage.AwaitingApproval, LocalToolStage.Executing }) progress?.Invoke(stage);
            return ExecuteAsync(request, call, cancellation);
        }
        public Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation)
        { Calls++; return Task.FromResult(new LocalToolResult(call.Id, true, "PRIVATE file content")); }
        public Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation)
            => Task.FromResult<IAsyncDisposable>(new Scope());
        private sealed class Scope : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    }
}
