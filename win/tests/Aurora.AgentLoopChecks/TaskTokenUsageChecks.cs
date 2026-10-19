using System.Net;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class TaskTokenUsageChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var message = new ChatMessage("Aurora", "结果", DurationMilliseconds: 303000, TokenUsage: new(12345));
        check(message.StatisticsText == "耗时 5分03秒 · Token 12,345", "task footer combines duration and exact formatted tokens");
        check((message with { TokenUsage = new(0) }).TokenUsageText == "Token 0", "confirmed zero tokens display as zero");
        check((message with { TokenUsage = new(123, false) }).TokenUsageText == "Token 已知 123" &&
            (message with { TokenUsage = new(0, false) }).TokenUsageText == "Token 未返回", "incomplete usage is visibly distinguished from a complete total");
        check(!(message with { IsUser = true }).HasStatistics && !(message with { TokenUsage = new(-1), DurationMilliseconds = null }).HasStatistics,
            "user rows and invalid token metadata have no footer");
        var legacy = message with { TokenUsage = null };
        check(legacy.StatisticsText == "耗时 5分03秒" && !JsonSerializer.Serialize(legacy).Contains("TokenUsage"), "duration-only histories remain compatible without invented token counts");
        var store = new ChatHistoryStore(Path.Combine(root, "token-history")); store.Save([message]);
        check(store.Load().Single() == message && store.Load().Single().StatisticsText == message.StatisticsText, "exact token metadata persists independently from reply text");
        check(RequestTokenUsage.Combine(new(100, false), new(50)) == new RequestTokenUsage(150, false) &&
            RequestTokenUsage.Combine(new(100), null) == new RequestTokenUsage(100, false), "combined steering receipts preserve missing-usage status");

        async Task<ChatMessage> RunGateway(string name, bool interrupt)
        {
            var data = Path.Combine(root, "task-token-usage", name);
            using var http = new HttpClient(new Handler(interrupt));
            var planner = new GatewayPlanner(new(http, new("https://fixture.invalid/"), "fixture"), data, tools: new Runtime());
            var reply = "";
            try { reply = (await planner.PlanAsync("读取", DesktopState.Initial, new(0,0,1600,1000), default)).Reply; }
            catch (InvalidOperationException) when (interrupt) { }
            return new ChatMessage("Aurora", reply, TokenUsage: planner.LastRequestTokenUsage);

        }
        var completed = await RunGateway("complete", false);
        check(completed.TokenUsage == new RequestTokenUsage(150) && completed.Text.Contains("最终结果"), "JSON gateway tool loop aggregates every model response into the saved result");
        var partial = await RunGateway("partial", true);
        check(partial.TokenUsage == new RequestTokenUsage(100, false) && partial.TokenUsageText == "Token 已知 100", "network interruption preserves received usage without claiming missing rounds are zero");

    }
    private sealed class Handler(bool interrupt) : HttpMessageHandler
    {
        private int _turn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (_turn++ > 0)
            {
                if (interrupt) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
                return Reply(new(new("最终结果", []), 50, TaskComplete: true));
            }
            return Reply(new(new("", []), 100, [new("read", "read_file", "{\"path\":\"fixture.txt\"}")]));
        }
        private static Task<HttpResponseMessage> Reply(GatewayReply reply) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new StringContent(JsonSerializer.Serialize(reply, JsonData.Options)) });
    }
    private sealed class Runtime : INativeLocalToolRuntime
    {
        public Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation) => Task.FromResult(new LocalToolResult(call.Id, true, "fixture"));
        public Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation) => Task.FromResult<IAsyncDisposable>(new Scope());
        private sealed class Scope : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    }

}
