using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class NativeToolChecks
{
    internal static async Task RunAsync(string root, Action<bool, string> check)
    {
        var upstream = new Provider();
        await using var gateway = Aurora.Gateway.Program.Build(new(Path.Combine(root, "native-gateway"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.test/")), upstream: upstream);
        gateway.Urls.Add("http://127.0.0.1:0"); await gateway.StartAsync();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var ledger = gateway.Services.GetRequiredService<TokenLedger>();
        var issued = ledger.Issue(new("native", 2_000_000, 1, ["light", "pro"]));
        var client = new GatewayClient(http, new(gateway.Urls.Single()), issued.Token);
        using var tools = new NativeToolRuntime(Path.Combine(root, "native-client"));
        GatewayPlanner Planner(string name) => new(client, Path.Combine(root, name), () => AgentVariant.Light, tools: tools);
        var screen = new ScreenArea(0, 0, 1600, 1000);
        var plan = await Planner("native-loop").PlanAsync("创建验收文件，然后读回验证", DesktopState.Initial, screen, default);
        check(plan.Reply == "native verified" && plan.Actions.Length == 0 && File.ReadAllText(Path.Combine(tools.Workspace, "native.txt")) == "native verified", "provider named calls execute real Aurora files then return verified reply");
        check(upstream.SawNativeCatalog && upstream.SawRawArguments, "native capability publishes named schemas and preserves function argument objects");
        check(ledger.Inspect(issued.Token).UsedTokens == 90, "three native rounds settle exact provider usage without Codex model fees");
        check(File.Exists(Path.Combine(root, "native-loop", "gateway-context", "planner-context.json")), "native planner retains independent durable semantic context");
        foreach (var mode in new[] { "legacy", "unknown", "bad-type", "extra", "duplicate-fields" })
        {
            upstream.Mode = mode;
            try { await Planner("reject-" + mode).PlanAsync("只在验收工作区读取文件", DesktopState.Initial, screen, default); check(false, mode); }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
            { check(true, "native provider rejects " + mode + " before execution"); }
        }
        upstream.Mode = "denied";
        try { await Planner("native-denied").PlanAsync("读取工作区外文件", DesktopState.Initial, screen, default); check(false, "denial"); }
        catch (InvalidOperationException) { check(upstream.DisabledAfterFailure, "native approval denial disables tools and prevents later component mutations"); }
        upstream.Mode = "denied-reply";
        try { await Planner("native-denied-reply").PlanAsync("读取工作区外文件", DesktopState.Initial, screen, default); check(false, "false success reply"); }
        catch (InvalidOperationException error) { check(error.Message.Contains("未批准"), "failed native operation cannot be replaced by a model success reply"); }
        foreach (var name in NativeToolCatalog.Names)
        {
            var definition = NativeToolCatalog.DefinitionsFor(true, true, true, true, true, true).Single(item => JsonSerializer.Serialize(item).Contains("\"name\":\"" + name + "\""));
            check(JsonSerializer.Serialize(definition).Contains("\"additionalProperties\":false"), "closed argument schema: " + name);
        }
        var request = new GatewayRequest("读取", "light", DesktopState.Initial, screen, "[]", "", "", [], false, NativeToolsAvailable: true);
        try { GatewayValidation.Request(request); check(false, "capability mismatch"); }
        catch (ArgumentException) { check(true, "native capability cannot be enabled without local runtime"); }
    }
    private sealed class Provider : HttpMessageHandler
    {
        internal string Mode = "success"; internal bool SawNativeCatalog, SawRawArguments, DisabledAfterFailure;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation));
            var value = body.RootElement; var messages = value.GetProperty("messages");
            if (value.TryGetProperty("tools", out var definitions))
            {
                var names = definitions.EnumerateArray().Select(item => item.GetProperty("function").GetProperty("name").GetString()).ToArray();
                SawNativeCatalog |= names.Length == NativeToolCatalog.Definitions.Length + (names.Contains("task_progress") ? 1 : 0) + (names.Contains("submit_plan") ? 1 : 0) && names.Contains("read_file") && !names.Contains(LocalTools.Name);
            }
            var count = messages.EnumerateArray().Count(item => item.GetProperty("role").GetString() == "tool");
            var priorCalls = messages.EnumerateArray().Where(item => item.GetProperty("role").GetString() == "assistant" && item.TryGetProperty("tool_calls", out _)).ToArray();
            if (priorCalls.Length > 0)
            {
                using var arguments = JsonDocument.Parse(priorCalls[0].GetProperty("tool_calls")[0].GetProperty("function").GetProperty("arguments").GetString()!);
                SawRawArguments |= arguments.RootElement.TryGetProperty("path", out _) && !arguments.RootElement.TryGetProperty("instruction", out _);
            }
            object choice;
            if (count < 2 && !(Mode.StartsWith("denied") && count > 0))
            {
                var name = Mode == "legacy" ? LocalTools.Name : Mode == "unknown" ? "unregistered" : count == 0 && Mode == "success" ? "write_file" : "read_file";
                var parameters = Mode switch
                {
                    "legacy" => "{\"instruction\":\"read file\"}", "bad-type" => "{\"path\":42}",
                    "extra" => "{\"path\":\"native.txt\",\"elevate\":true}",
                    "duplicate-fields" => "{\"path\":\"native.txt\",\"path\":\"other.txt\"}",
                    "denied" or "denied-reply" => JsonSerializer.Serialize(new { path = Path.Combine(Path.GetTempPath(), "outside-native-test.txt") }),
                    _ => count == 0 && Mode == "success" ? "{\"path\":\"native.txt\",\"content\":\"native verified\",\"overwrite\":false}" : "{\"path\":\"native.txt\"}"
                };
                choice = new { finish_reason = "tool_calls", message = new { content = (string?)null, tool_calls = new[] { new { id = "native_" + count, type = "function", function = new { name, arguments = parameters } } } } };
            }
            else
            {
                DisabledAfterFailure |= Mode == "denied" && !value.TryGetProperty("tools", out _);
                choice = new { finish_reason = "stop", message = new { content = JsonSerializer.Serialize(new ActionPlan("native verified", Mode == "denied" ? [new("set_cat_count", Count: 1)] : []), JsonData.Options) } };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { choice }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
        }
    }
}
