using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

internal static class CreationGatewayChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var path = Path.Combine(root, "vision-gateway"); Directory.CreateDirectory(path);
        var options = new GatewayOptions(path, TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/"));
        var ledger = new TokenLedger(path); var token = ledger.Issue(new("vision", 110000, 90, ["light", "pro"]));
        using var provider = new VisionProvider(); using var http = new HttpClient(provider); using var engine = new GatewayEngine(http, options, ledger);
        var request = new GatewayRequest("选择适合组件的壁纸", "light", new(1, 0, []), new(0, 0, 1600, 900), "[]", "", "", [], true, NativeToolsAvailable: true, DesktopCreationAvailable: true);
        var call = await engine.PlanAsync(token.Token, request, default);
        check(provider.Model == "deepseek-flash" && provider.Effort == "low" && provider.Thinking == "enabled", "Light desktop assistance routes to Flash with low thinking");
        check(call.ToolCalls!.Single().Name == "view_image" && call.ProviderContinuation is { Length: > 20 } && !call.ProviderContinuation.Contains("fixture reasoning"), "thinking tool reply uses opaque authenticated continuation");
        var bytes = new byte[131000]; bytes[0] = 0xff; bytes[1] = 0xd8; bytes[^2] = 0xff; bytes[^1] = 0xd9;
        var image = new ToolImage("image/jpeg", Convert.ToBase64String(bytes), 1280, 720);
        var turn = new LocalToolTurn(call.ToolCalls!, [new(call.ToolCalls![0].Id, true, "observed decoded wallpaper", image)], call.ProviderContinuation);
        var plan = await engine.PlanAsync(token.Token, request with { ToolHistory = [turn] }, default);
        check(plan.Plan.Actions.Single().Kind == "create_widget" && provider.SawImage && provider.SawReasoning && provider.SawCreationCatalog, "vision pixels and thinking continuation reach actual upstream request with creation schema");
        check(provider.ImageOnlyInUser && !provider.ImageInTool && ledger.Inspect(token.Token).UsedTokens == 60, "images use user content blocks, text-only tool metadata, and provider usage settlement");
        try { await engine.PlanAsync(token.Token, request with { Variant = "pro" }, default); check(false, "Pro wallpaper rejection"); }
        catch (GatewayFailure) { check(provider.Model == "deepseek-flash" && provider.Effort == "max", "Pro uses max thinking and rejects a desktop tool from the provider"); }
        check(!provider.LastDesktopCatalog && provider.LastSystem.Contains(AgentRolePolicy.Instructions("pro")), "Pro provider receives coding role and excludes wallpaper tool definitions");
        provider.ForceDesktopAction = true;
        try { await engine.PlanAsync(token.Token, request with { Variant = "pro" }, default); check(false, "Pro desktop action rejection"); }
        catch (GatewayFailure) { check(true, "Pro rejects a provider desktop action plan at the server boundary"); }
        provider.ForceDesktopAction = false;
        var before = provider.Calls;
        try { await engine.PlanAsync(token.Token, request with { ToolHistory = [turn with { ProviderContinuation = "invalid" }] }, default); check(false, "corrupt continuation"); }
        catch (GatewayFailure failure) { check(failure.Code == "invalid_continuation" && provider.Calls == before, "tampered continuation rejected before paid upstream call"); }
        var other = ledger.Issue(new("different-owner", 110000, 90, ["light"]));
        try { await engine.PlanAsync(other.Token, request with { ToolHistory = [turn] }, default); check(false, "foreign continuation"); }
        catch (GatewayFailure failure) { check(failure.Code == "invalid_continuation" && provider.Calls == before && ledger.Inspect(other.Token).UsedTokens == 0, "continuation cannot cross authenticated quota owners"); }
        try { GatewayValidation.Request(request with { DesktopCreationAvailable = false, ToolHistory = [turn] }); check(false, "unsupported image client"); }
        catch (InvalidDataException) { check(true, "old capability cannot send image tool history"); }
        try { LocalTools.ValidateHistory([turn with { Results = [new(turn.Calls[0].Id, false, "denied", image)] }]); check(false, "denied image"); }
        catch (ArgumentException) { check(true, "failed tools cannot attach vision payloads"); }
        var turns = Enumerable.Range(0, 5).Select(n => new LocalToolTurn([new("image_" + n, "view_image", "{\"path\":\"a.jpg\"}")], [new("image_" + n, true, "decoded", image)])).ToArray();
        LocalTools.ValidateHistory(turns); check(true, "valid historical images remain available without context rotation");
        check(ledger.Inspect(token.Token).ReservedTokens == 0, "vision and rejected continuation release all quota reservations");
        using var slowHttp = new HttpClient(new SlowProvider());
        using var slowEngine = new GatewayEngine(slowHttp, options with { TimeoutSeconds = 1, MaxThinkingTimeoutSeconds = 4 }, ledger);
        var slowReply = await slowEngine.PlanAsync(token.Token, request with { Variant = "pro" }, default);
        check(slowReply.Plan.Actions.Length == 0, "max thinking can complete after the ordinary request deadline");
        try { await slowEngine.PlanAsync(token.Token, request with { Variant = "light" }, default); check(false, "quick request deadline"); }
        catch (GatewayFailure failure) { check(failure.Code == "upstream_timeout" && ledger.Inspect(token.Token).ReservedTokens == 0, "quick requests retain their deadline and timeout releases reservations"); }
    }
    private sealed class SlowProvider : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            await Task.Delay(1400, cancellation);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = "stop", message = new { content = "{\"reply\":\"\",\"actions\":[]}" } } }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
        }
    }
    private sealed class VisionProvider : HttpMessageHandler
    {
        public int Calls; public string? Model, Effort, Thinking; public bool SawImage, SawReasoning, ImageOnlyInUser = true, ImageInTool, SawCreationCatalog, LastDesktopCatalog, ForceDesktopAction;
        public string LastSystem = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            Calls++; using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation)); var body = json.RootElement;
            Model = body.GetProperty("model").GetString(); Effort = body.GetProperty("reasoning_effort").GetString(); Thinking = body.GetProperty("thinking").GetProperty("type").GetString();
            SawCreationCatalog |= body.GetProperty("tools").EnumerateArray().Any(tool => tool.GetProperty("function").GetProperty("name").GetString() == "analyze_wallpaper");
            var messages = body.GetProperty("messages");
            LastDesktopCatalog = body.GetProperty("tools").EnumerateArray().Any(tool => tool.GetProperty("function").GetProperty("name").GetString() == "view_image");
            LastSystem = messages[0].GetProperty("content").GetString()!;
            foreach (var message in messages.EnumerateArray())
            {
                var role = message.GetProperty("role").GetString(); var content = message.GetProperty("content");
                if (role == "assistant") SawReasoning |= message.GetProperty("reasoning_content").GetString() == "fixture reasoning preserved only for provider";
                if (role == "tool") ImageInTool |= content.GetString()!.Contains("base64");
                if (content.ValueKind == JsonValueKind.Array)
                    foreach (var block in content.EnumerateArray().Where(block => block.GetProperty("type").GetString() == "image_url"))
                    { SawImage |= block.GetProperty("image_url").GetProperty("url").GetString()!.StartsWith("data:image/jpeg;base64,"); ImageOnlyInUser &= role == "user"; }
            }
            object choice = ForceDesktopAction || messages.EnumerateArray().Any(message => message.GetProperty("role").GetString() == "tool")
                ? new { finish_reason = "stop", message = new { content = JsonSerializer.Serialize(new ActionPlan("", [new("create_widget", Document: new("日历", "<p>日历</p>", 300, 200))]), JsonData.Options) } }
                : new { finish_reason = "tool_calls", message = new { content = (string?)null, reasoning_content = "fixture reasoning preserved only for provider", tool_calls = new[] { new { id = "view_1", type = "function", function = new { name = "view_image", arguments = "{\"path\":\"images/wall.jpg\"}" } } } } };
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { choice }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
        }
    }
}
