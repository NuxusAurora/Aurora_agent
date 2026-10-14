using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

internal static class ModelRoutingChecks
{
    private static ProviderConnectionUpdate Connection(string id, string model, string key, string format = "compatible") =>
        new(id, id, "https://" + id + ".invalid/v1/", key, model, format, ["default", "none", "low", "high", "xhigh"]);
    private static ProviderUpdate Update(params ProviderConnectionUpdate[] connections) =>
        new(Connections: connections, Light: new(connections[0].Id, "low"), Pro: new(connections[^1].Id, "high"));
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var directory = Path.Combine(root, "model-routing"); Directory.CreateDirectory(directory);
        var key = TokenLedger.Secret(); var secondKey = TokenLedger.Secret();
        var options = new GatewayOptions(directory, TokenLedger.Secret(), key, new("https://legacy.invalid/"));
        var legacyBytes = JsonSerializer.SerializeToUtf8Bytes(new { key, light_model = "ignored-old-model", pro_model = "ignored-old-pro", updated_at = (DateTimeOffset?)null });
        File.WriteAllBytes(Path.Combine(directory, "provider.json"), legacyBytes);
        var provider = new ProviderSettings(options);
        check(provider.Snapshot().LightModel == "deepseek-flash" && provider.Snapshot().Key == key &&
            File.ReadAllBytes(Path.Combine(directory, "provider.json")).SequenceEqual(legacyBytes), "legacy fixed-Flash credential file migrates in memory without rewriting data");

        var first = Connection("first", "vendor/model-a", key);
        var second = Connection("second", "model-b", secondKey, "openai");
        var update = Update(first, second);
        provider.Update(update);
        var original = provider.Snapshot();
        var status = JsonSerializer.Serialize(provider.Status(), JsonData.Options);
        check(!status.Contains(key) && !status.Contains(secondKey) && status.Contains("configured") && original.Light.Effort == "low" && original.Pro.Effort == "high",
            "admin status exposes independent models and efforts without credentials");
        check(new ProviderSettings(options).Snapshot().Connection("pro").Key == secondKey &&
            new ProviderSettings(options).Snapshot().Connection("light").Model == "vendor/model-a", "multiple endpoints, credentials, models and routes survive restart");
        var safeUpdate = update with { Connections = [first with { Key = null }, second with { Key = null }], ExpectedRevision = original.Revision };
        provider.Update(safeUpdate);
        check(provider.Snapshot().Connection("pro").Key == secondKey, "blank credentials preserve the corresponding connection secret");
        update.Connections![0] = first with { Model = "mutated-caller" };
        first.Efforts[0] = "xhigh";
        check(original.Connection("light").Model == "vendor/model-a" && original.Connection("light").Efforts[0] == "default",
            "request snapshots do not share mutable update arrays");
        first = Connection("first", "vendor/model-a", key); update = Update(first, second);
        void Reject(ProviderUpdate bad, string label)
        {
            var before = File.ReadAllBytes(Path.Combine(directory, "provider.json")); var revision = provider.Snapshot().Revision;
            try { provider.Update(bad); check(false, label); }
            catch (Exception error) when (error is ArgumentException or GatewayFailure)
            { check(provider.Snapshot().Revision == revision && File.ReadAllBytes(Path.Combine(directory, "provider.json")).SequenceEqual(before), label); }
        }
        Reject(update with { Light = new("absent", "low") }, "unknown route is rejected without changing persisted or live settings");
        Reject(update with { Light = new("first", "max") }, "unsupported reasoning effort is rejected atomically");
        Reject(Update(first, first), "duplicate connection identities are rejected atomically");
        Reject(Update(first with { Upstream = "http://public.invalid/" }, second), "public plaintext API endpoints are rejected");
        Reject(Update(first with { ContextWindow = 100, MaxOutputTokens = 200 }, second), "invalid manual model limits are rejected");
        Reject(Update(first with { Upstream = "https://other.invalid/v1/", Key = null }, second), "changing endpoint cannot silently forward the old secret");
        Reject(update with { ExpectedRevision = 0 }, "stale administrator edits cannot overwrite newer settings");
        try { provider.Candidate(first with { Upstream = "https://elsewhere.invalid/", Key = null }); check(false, "catalog secret isolation"); }
        catch (ArgumentException) { check(true, "unsaved model discovery also blocks forwarding a retained key to another endpoint"); }

        using var ledger = new TokenLedger(Path.Combine(directory, "ledger"));
        var token = ledger.Issue(new("model routing", 10000000, 90, ["light", "pro"]));
        using var handler = new RoutingHandler(); using var http = new HttpClient(handler);
        using var models = new ProviderModels(http); using var engine = new GatewayEngine(http, options, ledger, provider, models);
        var request = new GatewayRequest("回答已完成", "light", DesktopState.Initial, new(0, 0, 1600, 900), "[]", "", "", []);
        await engine.PlanAsync(token.Token, request, default);
        check(handler.Host == "first.invalid" && handler.Key == key && handler.Body!.Value.GetProperty("model").GetString() == "vendor/model-a" &&
            handler.Body.Value.GetProperty("reasoning_effort").GetString() == "low" && handler.Body.Value.TryGetProperty("max_tokens", out _) &&
            !handler.Body.Value.TryGetProperty("thinking", out _), "compatible light requests use the configured URL, key, model and low effort without DeepSeek extensions");
        await engine.PlanAsync(token.Token, request with { Variant = "pro" }, default);
        check(handler.Host == "second.invalid" && handler.Key == secondKey &&
            handler.Body!.Value.GetProperty("model").GetString() == "model-b" && handler.Body.Value.TryGetProperty("max_completion_tokens", out _) &&
            handler.Body.Value.GetProperty("reasoning_effort").GetString() == "high", "OpenAI pro requests use a different provider and its configured high effort");
        check(handler.MetadataHosts.Contains("first.invalid") && handler.MetadataHosts.Contains("second.invalid"),
            "metadata cache is isolated by API address and credential");

        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Waiting = waiting; handler.Release = release;
        var pending = engine.PlanAsync(token.Token, request, default); await waiting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var replacement = TokenLedger.Secret();
        provider.Update(Update(first with { Key = replacement, Model = "model-a-new", ContextWindow = 100000, MaxOutputTokens = 8000 }, second));
        check(handler.Key == key && handler.Body!.Value.GetProperty("model").GetString() == "vendor/model-a", "an in-flight call retains its original model, endpoint, key and effort");
        handler.Waiting = null; handler.Release = null; release.TrySetResult(); await pending;
        var metaBefore = handler.MetadataCalls;
        await engine.PlanAsync(token.Token, request, default);
        check(handler.Key == replacement && handler.Body!.Value.GetProperty("model").GetString() == "model-a-new" && handler.MetadataCalls == metaBefore,
            "new requests use updated routing and explicit provider limits without guessing /models metadata");
        provider.Update(Update(first with { ContextWindow = 100000, MaxOutputTokens = 8000 }, second) with { Light = new("first", "default") });
        await engine.PlanAsync(token.Token, request, default);
        check(!handler.Body!.Value.TryGetProperty("reasoning_effort", out _) && !handler.Body.Value.TryGetProperty("thinking", out _),
            "default reasoning sends no unsupported reasoning or thinking parameters");

        handler.ToolReply = true;
        var toolRequest = request with { LocalToolsAvailable = true, NativeToolsAvailable = true, DesktopCreationAvailable = true };
        var tool = await engine.PlanAsync(token.Token, toolRequest, default); handler.ToolReply = false;
        var turn = new LocalToolTurn(tool.ToolCalls!, [new(tool.ToolCalls![0].Id, true, "observed")], tool.ProviderContinuation);
        var paidBefore = handler.Calls;
        provider.Update(Update(first with { ContextWindow = 100000, MaxOutputTokens = 8000 }, second) with { Light = new("second", "high") });
        try { await engine.PlanAsync(token.Token, toolRequest with { ToolHistory = [turn] }, default); check(false, "cross-provider continuation"); }
        catch (GatewayFailure failure) { check(failure.Code == "invalid_continuation" && handler.Calls == paidBefore,
            "model routing changes reject old tool continuation before forwarding private reasoning or billing a new provider"); }
        provider.Update(Update(first with { ContextWindow = 100000, MaxOutputTokens = 8000 }, second with { Key = null, ClearKey = true }) with { Light = new("second", "high") });
        var used = ledger.Inspect(token.Token).UsedTokens;
        try { await engine.PlanAsync(token.Token, request, default); check(false, "cleared selected model"); }
        catch (GatewayFailure failure) { check(failure.Code == "provider_not_configured" && ledger.Inspect(token.Token).UsedTokens == used,
            "clearing the selected connection rejects planning before charging quota"); }
        check(ledger.Inspect(token.Token).ReservedTokens == 0 && ledger.Activity().Any(a => a.Model == "model-b") &&
            ledger.Activity().Any(a => a.Model == "model-a-new"), "all routing paths release reservations and record the actual selected model");

        // Real HTTP admin authorization and body size; fixture credentials never leave this isolated app.
        await using var app = Aurora.Gateway.Program.Build(options with { DataDirectory = Path.Combine(directory, "http") }, upstream: new RoutingHandler());
        app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new(app.Urls.Single()) };
        var endpoint = client.BaseAddress.GetLeftPart(UriPartial.Authority);
        var accounts = app.Services.GetRequiredService<AccountStore>(); accounts.Create(new("model_admin", "ModelAdminFixture!234", Administrator: true));
        async Task<HttpResponseMessage> Send(string route, object body, string? csrf = null)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(body, options: JsonData.Options) };
            message.Headers.Add("Origin", endpoint); if (csrf is not null) message.Headers.Add("X-Aurora-CSRF", csrf);
            return await client.SendAsync(message);
        }
        using (var r = await Send("admin/provider/models", first)) check(r.StatusCode == HttpStatusCode.Unauthorized, "model discovery requires administrator authentication");
        string csrf;
        using (var r = await Send("admin/login", new AccountLoginRequest("model_admin", "ModelAdminFixture!234")))
        { r.EnsureSuccessStatusCode(); csrf = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("csrf").GetString()!; }
        using (var r = await Send("admin/provider/models", first)) check(r.StatusCode == HttpStatusCode.Forbidden, "credential-bearing model discovery requires CSRF");
        using (var r = await Send("admin/provider/models", first, csrf))
        {
            r.EnsureSuccessStatusCode(); var text = await r.Content.ReadAsStringAsync();
            check(text.Contains("vendor/model-a") && !text.Contains(key), "authorized model discovery returns model identifiers and limits without echoing a key");
        }
        var many = Enumerable.Range(0, 20).Select(i => Connection("entry-" + i, "custom/model-" + i, key)).ToArray();
        using (var message = new HttpRequestMessage(HttpMethod.Put, "admin/provider") { Content = JsonContent.Create(Update(many), options: JsonData.Options) })
        {
            message.Headers.Add("Origin", endpoint); message.Headers.Add("X-Aurora-CSRF", csrf);
            using var r = await client.SendAsync(message); var text = await r.Content.ReadAsStringAsync();
            check(r.IsSuccessStatusCode && !text.Contains(key) && text.Contains("entry-19"), "bounded multi-model admin configuration larger than the old 4096-byte limit saves through HTTP");
        }
        using (var message = new HttpRequestMessage(HttpMethod.Put, "admin/provider") { Content = JsonContent.Create(Update(many) with { Light = new("absent", "low") }, options: JsonData.Options) })
        {
            message.Headers.Add("Origin", endpoint); message.Headers.Add("X-Aurora-CSRF", csrf);
            using var r = await client.SendAsync(message); var error = await r.Content.ReadFromJsonAsync<JsonElement>();
            check(r.StatusCode == HttpStatusCode.BadRequest && error.GetProperty("message").GetString()!.Contains("推理等级") && !error.ToString().Contains(key), "provider validation returns a specific credential-free form error");
        }
        await app.StopAsync();
    }
    internal static async Task Preview(string directory)
    {
        Directory.CreateDirectory(directory);
        await using var app = Aurora.Gateway.Program.Build(new(directory, TokenLedger.Secret(), null, new("https://preview.invalid/v1/")), upstream: new RoutingHandler());
        app.Services.GetRequiredService<AccountStore>().Create(new("preview_user", "PreviewFixture!234", Administrator: true));
        app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
        File.WriteAllText(Path.Combine(directory, "site-url.txt"), app.Urls.Single() + "/admin/");
        await app.WaitForShutdownAsync();
    }
    private sealed class RoutingHandler : HttpMessageHandler
    {
        public string? Host, Key; public JsonElement? Body;
        public readonly HashSet<string> MetadataHosts = [];
        public int Calls, MetadataCalls; public bool ToolReply;
        public TaskCompletionSource? Waiting, Release;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request))
            {
                MetadataCalls++; MetadataHosts.Add(request.RequestUri!.Host);
                var ids = request.RequestUri.Host == "second.invalid" ? new[] { "model-b" } : new[] { "vendor/model-a", "model-a-new" };
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { data = ids.Select(id => new { id, context_window = 1000000, max_output_tokens = 16384 }) }) };
            }
            Calls++; Host = request.RequestUri!.Host; Key = request.Headers.Authorization?.Parameter;
            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation)); Body = doc.RootElement.Clone();
            if (Waiting is { } waiting && Release is { } release) { waiting.TrySetResult(); await release.Task.WaitAsync(cancellation); }
            object message = ToolReply ? new { content = (string?)null, tool_calls = new[] { new { id = "route_tool", type = "function", function = new { name = "view_image", arguments = "{\"path\":\"fixture.jpg\"}" } } } } :
                new { content = JsonSerializer.Serialize(new ActionPlan("已完成", []), JsonData.Options) };
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = ToolReply ? "tool_calls" : "stop", message } },
                usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
        }
    }
}
