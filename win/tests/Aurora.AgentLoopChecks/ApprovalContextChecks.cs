using System.Net;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class ApprovalContextChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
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
    }
    private sealed class Handler(Action afterFirst) : HttpMessageHandler
    {
        public List<string> Contexts { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var input = JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation), JsonData.Options)!;
            Contexts.Add(input.Conversation);
            var first = Contexts.Count == 1;
            if (first) afterFirst();
            var reply = first ? new GatewayReply(new("", []), 1, [new("read", "read_file", "{\"path\":\"fixture.txt\"}")])
                : new GatewayReply(new("完成", []), 1, TaskComplete: true);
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
