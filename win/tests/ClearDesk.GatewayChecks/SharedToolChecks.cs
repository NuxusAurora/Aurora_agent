using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class SharedToolChecks
{
    internal static async Task RunAsync(string root, Action<bool, string> check)
    {
        var upstream = new Provider();
        await using var gateway = Aurora.Gateway.Program.Build(new(Path.Combine(root, "shared-tools"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.test/")), upstream: upstream);
        gateway.Urls.Clear(); gateway.Urls.Add("http://127.0.0.1:0"); await gateway.StartAsync();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var token = gateway.Services.GetRequiredService<TokenLedger>().Issue(new("tool-check", 2000000, 1, ["light", "pro"]));
        var client = new GatewayClient(http, new(gateway.Urls.Single()), token.Token);
        var runtime = new Runtime();
        GatewayPlanner Planner(string name, ILocalToolRuntime? tools) => new(client, Path.Combine(root, name), () => AgentVariant.Pro, tools: tools);
        var state = DesktopState.Initial; var screen = new ScreenArea(0, 0, 1600, 1000);
        var plan = await Planner("tool-success", runtime).PlanAsync("读取验收文件", state, screen, default);
        check(runtime.Calls == 1 && runtime.UserRequest == "读取验收文件" && plan.Actions is [{ Kind: "set_cat_count", Count: 1 }] && upstream.SawResult,
            "API tool call runs locally, returns observed result, then produces component plan");
        check(upstream.SawModel == "deepseek-flash" && gateway.Services.GetRequiredService<TokenLedger>().Inspect(token.Token).UsedTokens == 60,
            "API tool rounds retain requested model and settle each provider response");
        var longCalls = Enumerable.Range(1, 3).Select(index => new LocalToolCall("large_" + index, LocalTools.Name, "读取验收内容")).ToArray();
        var longHistory = new LocalToolTurn(longCalls, longCalls.Select(call => new LocalToolResult(call.Id, true, new string('文', 16000))).ToArray());
        var large = await client.PlanAsync(new("读取", "pro", state, screen, new string('文', 32768), "", "", DockSettings.AllowedItems, true, [longHistory]), default);
        check(large.Plan.Actions.Length == 1, "valid escaped Chinese tool history fits the bounded HTTP request body");
        check(!JsonSerializer.Serialize(new GatewayReply(new("", []), 0), JsonData.Options).Contains("tool_calls"), "component-only replies omit new fields for old strict clients");
        async Task Reject(string mode, string name, ILocalToolRuntime? tools = null)
        {
            upstream.Mode = mode;
            try { await Planner(name, tools ?? runtime).PlanAsync("读取验收文件", state, screen, default); check(false, name); }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException) { check(true, name); }
        }
        var before = runtime.Calls;
        await Reject("duplicate", "duplicate tool IDs are rejected without replay");
        check(runtime.Calls == before + 1, "duplicate request performed the local operation only once");
        before = runtime.Calls;
        await Reject("unknown", "unknown provider functions never execute locally");
        check(runtime.Calls == before, "unknown function preserves local runtime state");
        runtime.Fail = true; upstream.Mode = "success";
        await Reject("success", "failed local tool blocks later component mutations");
        check(upstream.DisabledAfterFailure, "failure result is returned to provider with further tools disabled");
        runtime.Fail = false; runtime.Delay = true; upstream.Mode = "success";
        using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(250)))
        {
            try { await Planner("tool-cancel", runtime).PlanAsync("读取验收文件", state, screen, cancellation.Token); check(false, "API cancellation"); }
            catch (OperationCanceledException) { check(true, "API cancellation reaches the local runtime and returns no plan"); }
        }
        runtime.Delay = false;
        upstream.Mode = "success";
        try { await Planner("no-runtime", null).PlanAsync("读取验收文件", state, screen, default); check(false, "runtime absent"); }
        catch (InvalidOperationException) { check(true, "API client without local runtime cannot accept tool calls"); }
        upstream.Mode = "legacy";
        var legacy = await Planner("legacy-client", null).PlanAsync("显示小猫", state, screen, default);
        check(legacy.Actions is [{ Kind: "set_cat_count", Count: 1 }], "old component-only API clients retain their contract");
        try
        {
            LocalTools.ValidateHistory([new([new("c", LocalTools.Name, "读取")], [new("different", true, "结果")])]);
            check(false, "mismatched output");
        }
        catch (ArgumentException) { check(true, "mismatched tool result IDs are rejected"); }
    }
    private sealed class Runtime : ILocalToolRuntime
    {
        internal int Calls; internal string? UserRequest; internal bool Fail, Delay;
        public async Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation)
        {
            Calls++; UserRequest = request;
            if (Delay) await Task.Delay(10000, cancellation);
            return new(call.Id, !Fail, Fail ? "native approval rejected the requested operation" : "observed file content");
        }
    }
    private sealed class Provider : HttpMessageHandler
    {
        internal string Mode = "success", SawModel = ""; internal bool SawResult, DisabledAfterFailure;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation));
            var value = body.RootElement; SawModel = value.GetProperty("model").GetString()!;
            var messages = value.GetProperty("messages");
            var hasResult = messages.EnumerateArray().Any(message => message.GetProperty("role").GetString() == "tool");
            object answer;
            if (Mode != "legacy" && (!hasResult || Mode == "duplicate"))
                answer = new { finish_reason = "tool_calls", message = new { content = (string?)null, tool_calls = new[] { new { id = "call_1", type = "function", function = new { name = Mode == "unknown" ? "unregistered_shell" : LocalTools.Name, arguments = "{\"instruction\":\"读取验收文件并读回内容\"}" } } } } };
            else
            {
                if (hasResult)
                {
                    var output = messages.EnumerateArray().Last().GetProperty("content").GetString()!;
                    SawResult |= output.Contains("observed file content");
                    DisabledAfterFailure |= output.Contains("native approval rejected") && !value.TryGetProperty("tools", out _);
                }
                answer = new { finish_reason = "stop", message = new { content = JsonSerializer.Serialize(new ActionPlan("", [new("set_cat_count", Count: 1)]), JsonData.Options) } };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { answer }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
        }
    }
}
