using System.Net;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class ApprovalContextChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var prefsRoot = Path.Combine(root, "thinking-preferences");
        var preference = new ThinkingPreferences(prefsRoot); preference.Select(4);
        check(new ThinkingPreferences(prefsRoot).Gear == 4 && preference.Effort == "max", "last selected thinking gear survives restart");
        File.WriteAllText(Path.Combine(prefsRoot, "thinking-gear.txt"), "0");
        check(new ThinkingPreferences(prefsRoot).Gear == 1 && new ThinkingPreferences(prefsRoot).Effort == "low", "legacy P preference migrates to forward one");
        try { preference.Select(0); check(false, "P is not a selectable gear"); }
        catch (ArgumentOutOfRangeException) { check(preference.Gear == 4, "removed P cannot change the selected gear"); }
        var blocked = Path.Combine(root, "thinking-blocked"); File.WriteAllText(blocked, "fixture");
        var failed = new ThinkingPreferences(blocked);
        try { failed.Select(4); check(false, "thinking storage failure"); }
        catch (IOException) { check(failed.Gear == 3, "failed thinking save never publishes an unsaved choice"); }
        foreach (var variant in new[] { AgentVariant.Light, AgentVariant.Pro })
        {
            var enabled = true;
            using var handler = new Handler(() => enabled = false);
            using var http = new HttpClient(handler);
            var planner = new GatewayPlanner(new(http, new("https://fixture.invalid/"), "fixture"),
                Path.Combine(root, "approval-" + variant), () => variant, tools: new Runtime(), approvalEnabled: () => enabled);
            await planner.PlanAsync("读取文件并完成", DesktopState.Initial, new(0, 0, 1600, 1000), default);
            check(handler.Contexts.All(context => context.Contains("客户端结果链接呈现") && context.Contains("Windows绝对路径") && context.Contains("不编造地址")),
                variant + " result links and verified destinations reach model on every tool round");
            check(handler.Contexts[0].Contains("一键批准已开启") && handler.Contexts[0].Contains("不要在聊天中") &&
                handler.Contexts[0].Contains("高风险") && handler.Contexts[0].Contains("缺少完成任务必需的信息"),
                variant + " approval-on reaches model with direct execution, high-risk and clarification boundaries");
            check(handler.Contexts[1].Contains("一键批准已关闭") && !handler.Contexts[1].Contains("一键批准已开启"),
                variant + " switch is refreshed between tool rounds");
        }
        using var defaultHandler = new Handler(() => { });
        using var defaultHttp = new HttpClient(defaultHandler);
        var defaultPlanner = new GatewayPlanner(new(defaultHttp, new("https://fixture.invalid/"), "fixture"),
            Path.Combine(root, "approval-default"), () => AgentVariant.Light, tools: new Runtime());
        await defaultPlanner.PlanAsync("读取文件", DesktopState.Initial, new(0, 0, 1600, 1000), default);
        check(defaultHandler.Contexts.All(value => value.Contains("一键批准已关闭")), "unbound planners retain manual approval by default");
        foreach (var variant in new[] { AgentVariant.Light, AgentVariant.Pro })
        {
            var mode = ToolPermissionMode.FullAccess;
            var effort = "low";
            using var fullHandler = new Handler(() => { mode = ToolPermissionMode.Manual; effort = "max"; });
            using var fullHttp = new HttpClient(fullHandler);
            var fullPlanner = new GatewayPlanner(new(fullHttp, new("https://fixture.invalid/"), "fixture"),
                Path.Combine(root, "full-access-" + variant), () => variant, tools: new Runtime(), permissionMode: () => mode, reasoningEffort: () => effort);
            await fullPlanner.PlanAsync("运行项目预览并验证", DesktopState.Initial, new(0, 0, 1600, 1000), default);
            check(fullHandler.Contexts[0].Contains("完全访问已开启") && fullHandler.Contexts[0].Contains("直接调用工具执行并验证") &&
                fullHandler.Contexts[0].Contains("只能由本人在客户端界面选择"), variant + " full-access context reflects client authority and direct execution");
            check(fullHandler.Contexts[1].Contains("一键批准已关闭") && !fullHandler.Contexts[1].Contains("完全访问已开启"),
                variant + " leaving full access updates the next model turn without persisting its permission");
            check(fullHandler.Efforts.SequenceEqual(new[] { "low", "max" }), variant + " throttle is read on each model turn during a task");
        }
    }
    private sealed class Handler(Action afterFirst) : HttpMessageHandler
    {
        public List<string> Contexts { get; } = [];
        public List<string?> Efforts { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var input = JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation), JsonData.Options)!;
            Contexts.Add(input.Conversation);
            Efforts.Add(input.ReasoningEffort);
            var first = Contexts.Count == 1;
            if (first) afterFirst();
            var reply = first ? new GatewayReply(new("", []), 1, [new("read", "read_file", "{\"path\":\"fixture.txt\"}")])
                : new GatewayReply(new("完成", []), 1, TaskComplete: true);
            if (input.ReasoningEffort is { } effort) reply = reply with { Reasoning = new(effort, effort) };
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(reply, JsonData.Options)) };
        }
    }
    private sealed class Runtime : INativeLocalToolRuntime
    {
        public Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation)
            => Task.FromResult(new LocalToolResult(call.Id, true, "真实读回"));
        public Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation) => Task.FromResult<IAsyncDisposable>(new Scope());
        private sealed class Scope : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    }
}
