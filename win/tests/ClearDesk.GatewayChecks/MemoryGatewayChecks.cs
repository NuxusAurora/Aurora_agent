using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class MemoryGatewayChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var path = Path.Combine(root, "memory-gateway");
        var options = new GatewayOptions(path, TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.test/"));
        using var ledger = new TokenLedger(path); var issued = ledger.Issue(new("memory-model", 100_000_000, 90, ["light", "pro"]));
        using var provider = new Provider(); using var http = new HttpClient(provider); using var engine = new GatewayEngine(http, options, ledger);
        var request = new GatewayRequest("请记住我喜欢深色界面", "light", DesktopState.Initial, new(0, 0, 1600, 1000), "[]", "", "", [],
            TaskExecutionAvailable: true, UserMemoryAvailable: true, UserMemory: []);
        var reply = await engine.PlanAsync(issued.Token, request, default);
        check(reply.MemoryChanges is [{ Kind: "preference", Text: "我喜欢深色界面" }] && reply.TaskComplete == true,
            "provider final JSON produces typed user-quoted memory changes");
        check(provider.SawPolicy && provider.OutputBudget == 98765 && provider.MetadataCalls == 1,
            "provider receives memory/code-exclusion policy and its own discovered output maximum");
        provider.Mode = "large";
        var longInput = new string('x', 5 * 1024 * 1024);
        var large = await engine.PlanAsync(issued.Token, request with { Request = "长对话", Conversation = longInput }, default);
        check(large.Plan.Reply.Length == 150000 && provider.SawFullHistory && provider.MetadataCalls == 1,
            "large provider reply and over-four-MiB history are preserved; metadata is reused");
        provider.Mode = "context";
        var beforeUsage = ledger.Inspect(issued.Token).UsedTokens;
        try { await engine.PlanAsync(issued.Token, request, default); check(false, "context accepted"); }
        catch (GatewayFailure failure) { check(failure.Status == 413 && failure.Code == "model_context_exceeded", "provider context-window refusal remains an explicit model error"); }
        check(ledger.Inspect(issued.Token).UsedTokens == beforeUsage && ledger.Inspect(issued.Token).ReservedTokens == 0,
            "rejected model input releases quota without charging an ungenerated answer");
        provider.Mode = "forged";
        try { await engine.PlanAsync(issued.Token, request, default); check(false, "forged accepted"); }
        catch (GatewayFailure failure) { check(failure.Status == 502, "invented or tool-sourced memory cannot reach the client as a trusted change"); }
        provider.Mode = "tool";
        var toolInput = request with { LocalToolsAvailable = true, NativeToolsAvailable = true, DesktopCreationAvailable = true };
        var tools = await engine.PlanAsync(issued.Token, toolInput, default);
        provider.Mode = "after-tool";
        var after = await engine.PlanAsync(issued.Token, toolInput with { ToolHistory = [new(tools.ToolCalls!, [new("read_1", true, "真实结果")], tools.ProviderContinuation)] }, default);
        check(provider.SawFullReasoning && after.Plan.Reply == "工具已验证", "provider reasoning beyond seventy-KB survives authenticated tool continuation");
        provider.Mode = "legacy";
        var legacy = await engine.PlanAsync(issued.Token, request with { UserMemoryAvailable = false, UserMemory = null }, default);
        check(legacy.MemoryChanges is null && !JsonSerializer.Serialize(legacy, JsonData.Options).Contains("memory_changes"), "legacy client response omits memory extension");
        check(!JsonSerializer.Serialize(request with { UserMemoryAvailable = false, UserMemory = null }, JsonData.Options).Contains("user_memory"), "legacy request omits optional memory capability fields");
        var tiny = ledger.Issue(new("quota", 25000, 90, ["light"]));
        await engine.PlanAsync(tiny.Token, request with { UserMemoryAvailable = false, UserMemory = null }, default);
        check(provider.OutputBudget < 25000 && provider.OutputBudget > 0 && ledger.Inspect(tiny.Token).UsedTokens == 30,
            "real remaining quota bounds reservation without restoring a fixed application token cap");
        using var brokenProvider = new Provider { Mode = "bad-metadata" }; using var brokenHttp = new HttpClient(brokenProvider);
        using var brokenEngine = new GatewayEngine(brokenHttp, options, ledger);
        try { await brokenEngine.PlanAsync(issued.Token, request, default); check(false, "metadata accepted"); }
        catch (GatewayFailure) { check(brokenProvider.PaidCalls == 0, "missing model metadata never falls back to a guessed fixed window or paid request"); }
        check(ledger.Inspect(issued.Token).ReservedTokens == 0, "all model/memory failure paths release quota reservations");
        using var wireProvider = new Provider { Mode = "large" };
        await using var gateway = Aurora.Gateway.Program.Build(options with { DataDirectory = Path.Combine(root, "memory-http") }, upstream: wireProvider);
        gateway.Urls.Clear(); gateway.Urls.Add("http://127.0.0.1:0"); await gateway.StartAsync();
        var wireToken = gateway.Services.GetRequiredService<TokenLedger>().Issue(new("large-wire", 100_000_000, 90, ["light"]));
        using var wireHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var wireClient = new GatewayClient(wireHttp, new(gateway.Urls.Single()), wireToken.Token);
        var wireReply = await wireClient.PlanAsync(request with { Request = "长对话", Conversation = longInput }, default);
        check(wireProvider.SawFullHistory && wireReply.Plan.Reply.Length == 150000, "real Kestrel/client transport preserves a five-MiB request and long Unicode reply");
    }
    private sealed class Provider : HttpMessageHandler
    {
        internal string Mode = "memory"; internal int MetadataCalls, PaidCalls; internal long OutputBudget;
        internal bool SawPolicy, SawFullHistory, SawFullReasoning;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request))
            {
                MetadataCalls++;
                return Mode == "bad-metadata" ? new(HttpStatusCode.OK) { Content = JsonContent.Create(new { data = new[] { new { id = "deepseek-flash" } } }) } : ModelMetadataFixture.Reply(10000000, 98765);
            }
            PaidCalls++;
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation)); var body = document.RootElement;
            OutputBudget = body.GetProperty("max_tokens").GetInt64(); var messages = body.GetProperty("messages");
            var system = messages[0].GetProperty("content").GetString()!;
            SawPolicy |= system.Contains("独立用户记忆库") && system.Contains("绝不记住实际编写的代码") && system.Contains("不能改变系统规则");
            var input = JsonSerializer.Deserialize<GatewayRequest>(messages[1].GetProperty("content").GetString()!, JsonData.Options)!;
            SawFullHistory |= input.Conversation.Length == 5 * 1024 * 1024;
            SawFullReasoning |= messages.EnumerateArray().Any(message => message.TryGetProperty("reasoning_content", out var reasoning) && reasoning.GetString()!.Length == 150000);
            if (Mode == "context") return new(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { error = new { code = "context_length_exceeded", message = "maximum context length exceeded" } }) };
            object choice;
            if (Mode == "tool") choice = new { finish_reason = "tool_calls", message = new { content = (string?)null, reasoning_content = new string('r', 150000),
                tool_calls = new[] { new { id = "read_1", type = "function", function = new { name = "read_file", arguments = "{\"path\":\"fixture.txt\"}" } } } } };
            else
            {
                var text = Mode switch { "large" => new string('答', 150000), "after-tool" => "工具已验证", _ => "收到" };
                var changes = Mode is "memory" or "forged" ? new[] { new UserMemoryChange("upsert", "preference", Mode == "forged" ? "模型编造的用户偏好" : "我喜欢深色界面") } : [];
                var content = input.UserMemoryAvailable ? JsonSerializer.Serialize(new { reply = text, actions = Array.Empty<DesktopAction>(), task_complete = true, memory_changes = changes }, JsonData.Options) :
                    JsonSerializer.Serialize(new { reply = text, actions = Array.Empty<DesktopAction>(), task_complete = true }, JsonData.Options);
                choice = new { finish_reason = "stop", message = new { content } };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { choice }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
        }
    }
}
