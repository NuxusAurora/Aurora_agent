using System.Net;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class SteeringChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        using var handler = new Handler();
        using var http = new HttpClient(handler);
        var data = Path.Combine(root, "steering");
        var runtime = new Runtime();
        var planner = new GatewayPlanner(new(http, new("https://fixture.invalid/"), "fixture"), data, () => AgentVariant.Light, tools: runtime);
        var progress = new List<string>();
        using var cancellation = new CancellationTokenSource();
        var pending = planner.PlanAsync("读取文件后继续整理桌面", DesktopState.Initial, new(0, 0, 1600, 1000), cancellation.Token, progress.Add);
        await handler.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var id = new TaskJournal(data).Current!.Id;
        cancellation.Cancel();
        try { await pending; throw new Exception("Expected cancelled model turn"); } catch (OperationCanceledException) { }
        check(runtime.Disposed && runtime.Calls == 1, "interrupted request releases its tool scope and preserves completed tools");
        check(progress.Contains("正在读取文件…") && progress.All(value => !value.Contains("fixture.txt")), "activity reports the current operation without arguments or model text");
        const string adjustment = "先别整理，改成只添加时钟\n时钟放左上角";
        check(planner.SteerTask(adjustment), "steering resumes the active goal rather than creating an unrelated task");
        await planner.PlanAsync(adjustment, DesktopState.Initial, new(0, 0, 1600, 1000), default);
        var checkpoint = new TaskJournal(data).Current!;
        check(checkpoint.Id == id && checkpoint.Steps.Single().State == "success" && runtime.Calls == 1,
            "steering retains checkpoint identity and never replays completed tools");
        check(handler.Last!.Request.Contains("读取文件后继续整理桌面") && handler.Last.Request.EndsWith(adjustment) &&
            handler.Last.Conversation.Contains("真实读回"), "original goal, ordered corrections and actual effects reach the next model turn");
        planner.ReportExecution("读取文件后继续整理桌面", true, "迟到的旧结果");
        check(new TaskJournal(data).Current is not null, "an old request cannot complete the redirected goal");
        planner.ReportExecution(adjustment, true, "实际完成");
        check(new TaskJournal(data).Current is null, "redirected goal completes only after matching execution feedback");
        check(!planner.SteerTask("另一个任务"), "completed task cannot be silently resumed by steering");

        var journal = new TaskJournal(Path.Combine(root, "steering-unknown"));
        journal.Start("写入文件"); journal.Before(new("write", "write_file", "{\"path\":\"target.txt\",\"content\":\"x\",\"overwrite\":true}"));
        journal.Set("interrupted", verification: "window:42");
        journal.Steer("改方向");
        check(journal.Current!.NeedsObservation && journal.Current.Verification == "window:42" &&
            journal.Current.Steps.Single().State == "unconfirmed", "steering retains unknown effects and required verification");
        check(!journal.IsFreshObservation(new("wrong", "read_file", "{\"path\":\"other.txt\"}"), "") &&
            journal.IsFreshObservation(new("right", "read_file", "{\"path\":\"target.txt\"}"), ""), "steering cannot bypass same-target observation");
        var component = new TaskJournal(Path.Combine(root, "steering-component"));
        component.Start("组件修改"); component.Set("executing"); component.Set("interrupted"); component.Steer("修订组件");
        check(component.Current!.NeedsObservation, "component interruption retains its unknown execution state");
        var controller = new DesktopController(new(1, 0, []), new(0, 0, 1600, 1000), new Store(), new Host(), new External());
        using var stopped = new CancellationTokenSource();
        var actionProgress = new List<string>();
        try
        {
            await controller.ExecuteAsync(new("", [new("set_clock_count", Count: 1), new("move_widget", Target: "clock-1", Anchor: "top_left")]),
                0, stopped.Token, progress: kind => { actionProgress.Add(kind); if (kind == "move_widget") stopped.Cancel(); });
            throw new Exception("Expected component boundary cancellation");
        }
        catch (OperationCanceledException)
        {
            check(actionProgress.SequenceEqual(new[] { "set_clock_count", "move_widget" }) && controller.Snapshot.Revision == 1 &&
                controller.Snapshot.Widgets is [{ Kind: "clock" }], "component progress follows actual action order and cancellation prevents remaining mutations");
        }

        async Task RejectStream(string wire, string label)
        {
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(wire));
            try { await GatewayStreaming.ReadAsync(stream, _ => { }, default); throw new Exception("Expected invalid stream"); }
            catch (Exception error) when (error is InvalidDataException or JsonException or InvalidOperationException) { check(true, label); }
        }
        await RejectStream("{\"type\":\"progress\",\"activity\":\"thinking\"}\n", "progress-only truncation never becomes an executable plan");
        await RejectStream("{\"type\":\"progress\",\"activity\":\"secret model content\"}\n", "progress rejects arbitrary model/server text");
        await RejectStream("{\"type\":\"result\",\"reply\":{\"plan\":{\"reply\":\"ok\",\"actions\":[]},\"used_tokens\":1}}\n{\"type\":\"progress\",\"activity\":\"thinking\"}\n",
            "data following a final result fails closed");
    }
    private sealed class Handler : HttpMessageHandler
    {
        public readonly TaskCompletionSource Waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _turn;
        public GatewayRequest? Last;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Last = JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation), JsonData.Options)!;
            var index = _turn++;
            if (index == 1) { Waiting.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellation); }
            var reply = index == 0 ? new GatewayReply(new("", []), 1, [new("read", "read_file", "{\"path\":\"fixture.txt\"}")])
                : new GatewayReply(new("完成", []), 1, TaskComplete: true);
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(reply, JsonData.Options)) };
        }
    }
    private sealed class Runtime : INativeLocalToolRuntime
    {
        public int Calls; public bool Disposed;
        public Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation)
        { Calls++; return Task.FromResult(new LocalToolResult(call.Id, true, "真实读回")); }
        public Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation)
        { Disposed = false; return Task.FromResult<IAsyncDisposable>(new Scope(this)); }
        private sealed class Scope(Runtime owner) : IAsyncDisposable
        { public ValueTask DisposeAsync() { owner.Disposed = true; return ValueTask.CompletedTask; } }
    }
    private sealed class Store : IStateStore { public void Save(DesktopState state) { } }
    private sealed class Host : IWidgetHost { public void Apply(DesktopState state) { } }
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
            => throw new Exception("Unexpected external action");
    }
}
