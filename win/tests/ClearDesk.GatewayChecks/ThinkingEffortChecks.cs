using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class ThinkingEffortChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        Directory.CreateDirectory(root);
        var secret = TokenLedger.Secret();
        var options = new GatewayOptions(root, TokenLedger.Secret(), secret, new("https://fixture.invalid/v1/"));
        var provider = new ProviderSettings(options);
        ProviderConnectionUpdate Connection(string format = "compatible") => new("fixture", "fixture", "https://fixture.invalid/v1/", secret,
            "fixture", format, format == "deepseek" ? ["none", "low", "high", "max"] : ["none", "low", "medium", "high", "max"], ContextWindow: 1000000, MaxOutputTokens: 8192);
        void Configure(string format = "compatible") => provider.Update(new(Connections: [Connection(format)], Light: new("fixture", "low"), Pro: new("fixture", "max")));
        Configure();
        using var ledger = new TokenLedger(Path.Combine(root, "ledger"));
        var token = ledger.Issue(new("thinking", 10000000, 90, ["light", "pro"]));
        using var handler = new Handler(); using var http = new HttpClient(handler);
        using var engine = new GatewayEngine(http, options, ledger, provider);
        var request = new GatewayRequest("回答完成", "pro", DesktopState.Initial, new(0, 0, 1600, 900), "[]", "", "", []);
        var revision = provider.Snapshot().Revision;
        foreach (var effort in new[] { "none", "low", "medium", "high", "max" })
        {
            var reply = await engine.PlanAsync(token.Token, request with { ReasoningEffort = effort }, default);
            check(handler.Body!.Value.GetProperty("reasoning_effort").GetString() == effort && reply.Reasoning == new ReasoningReceipt(effort, effort), "per-request thinking " + effort + " reaches upstream with acknowledgement");
        }
        check(provider.Snapshot().Revision == revision && provider.Snapshot().Pro.Effort == "max", "client gears never mutate global model routing");
        var before = handler.Calls;
        try { await engine.PlanAsync(token.Token, request with { ReasoningEffort = "ultra" }, default); check(false, "invalid gear"); }
        catch (ArgumentException) { check(handler.Calls == before, "invalid thinking gear is rejected before provider use"); }
        Configure("deepseek");
        var mapped = await engine.PlanAsync(token.Token, request with { ReasoningEffort = "medium" }, default);
        check(mapped.Reasoning == new ReasoningReceipt("medium", "high") && handler.Body!.Value.GetProperty("reasoning_effort").GetString() == "high", "DeepSeek medium uses its documented high mapping");
        await engine.PlanAsync(token.Token, request with { ReasoningEffort = "none" }, default);
        check(handler.Body!.Value.GetProperty("thinking").GetProperty("type").GetString() == "disabled", "P disables DeepSeek thinking");
        handler.Tools = true;
        var toolRequest = request with { LocalToolsAvailable = true, NativeToolsAvailable = true, DesktopCreationAvailable = false, ReasoningEffort = "low" };
        var tools = await engine.PlanAsync(token.Token, toolRequest, default); handler.Tools = false;
        check(tools.ProviderContinuation is not null && tools.Reasoning?.Applied == "low", "real Pro capability without desktop creation retains thinking and a sealed tool continuation");
        var next = await engine.PlanAsync(token.Token, toolRequest with { ReasoningEffort = "max", ToolHistory = [new(tools.ToolCalls!, [new("image", true, "observed")], tools.ProviderContinuation)] }, default);
        check(next.Reasoning?.Applied == "max" && handler.Body!.Value.GetProperty("messages").EnumerateArray().Any(m => m.TryGetProperty("reasoning_content", out var r) && r.GetString() == "private thinking"), "changing gears preserves sealed reasoning across tool rounds");
        var connection = Connection() with { Efforts = ["low"] };
        provider.Update(new(Connections: [connection], Light: new("fixture", "low"), Pro: new("fixture", "low")));
        var used = ledger.Inspect(token.Token).UsedTokens; before = handler.Calls;
        try { await engine.PlanAsync(token.Token, request with { ReasoningEffort = "max" }, default); check(false, "unsupported gear"); }
        catch (GatewayFailure failure) { check(failure.Code == "reasoning_unsupported" && handler.Calls == before && ledger.Inspect(token.Token).UsedTokens == used, "unsupported gear rejects without model use or charging"); }
        using var old = new HttpClient(new OldGateway());
        try { await new GatewayClient(old, new("http://localhost/"), "fixture").PlanAsync(request with { ReasoningEffort = "low" }, default); check(false, "old gateway"); }
        catch (InvalidDataException) { check(true, "client refuses unacknowledged reasoning rather than claiming success"); }
        check(ledger.Inspect(token.Token).ReservedTokens == 0, "thinking requests leave no quota reservations");
        await using var app = Aurora.Gateway.Program.Build(options with { DataDirectory = Path.Combine(root, "http") }, upstream: new Handler());
        app.Services.GetRequiredService<ProviderSettings>().Update(new(Connections: [Connection()], Light: new("fixture", "low"), Pro: new("fixture", "max")));
        app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
        try
        {
            var httpToken = app.Services.GetRequiredService<TokenLedger>().Issue(new("HTTP thinking", 1000000, 90, ["pro"]));
            using var client = new HttpClient();
            var reply = await new GatewayClient(client, new(app.Urls.Single()), httpToken.Token).PlanAsync(request with { ReasoningEffort = "medium" }, default);
            check(reply.Reasoning == new ReasoningReceipt("medium", "medium"), "authenticated Kestrel/client transport round-trips the actual thinking receipt");
        }
        finally { await app.StopAsync(); }
    }
    private sealed class OldGateway : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new GatewayReply(new("完成", []), 0), options: JsonData.Options) });
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal JsonElement? Body; internal int Calls; internal bool Tools;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Calls++; using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation)); Body = doc.RootElement.Clone();
            object message = Tools ? new { content = (string?)null, reasoning_content = "private thinking", tool_calls = new[] { new { id = "image", type = "function", function = new { name = "read_file", arguments = "{\"path\":\"fixture.txt\"}" } } } } : new { content = "{\"reply\":\"完成\",\"actions\":[]}" };
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = Tools ? "tool_calls" : "stop", message } }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
        }
    }
}
