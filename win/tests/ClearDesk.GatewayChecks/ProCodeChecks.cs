using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class ProCodeChecks
{
    public static async Task Run(string root, string? liveResponse = null)
    {
        Directory.CreateDirectory(root);
        var checks = new List<string>();
        void Check(bool value, string label) { if (!value) throw new Exception(label); checks.Add(label); Console.WriteLine("PASS " + label); }
        void Reject(Action action, string label)
        { try { action(); throw new Exception("Expected rejection: " + label); } catch (InvalidDataException) { Check(true, label); } }
        var content = "<svg>" + new string('x', 40000) + "</svg>";
        var call = new LocalToolCall("code_write", "write_file", JsonSerializer.Serialize(new { path = "pelican.svg", content, overwrite = false }));
        LocalTools.ValidateCalls([call]);
        Check(true, "new file tool accepts code beyond both old text and argument caps");
        Reject(() => LocalTools.ValidateCalls([call], false), "legacy client file cap remains enforced");
        var oversized = call with { Instruction = JsonSerializer.Serialize(new { path = "pelican.svg", content = new string('x', NativeToolCatalog.MaximumFileText + 1), overwrite = false }) };
        Reject(() => LocalTools.ValidateCalls([oversized]), "large file payload remains bounded");
        Reject(() => LocalTools.ValidateCalls([new("shell", "run_shell", JsonSerializer.Serialize(new { script = new string('x', 8001), working_directory = "." }))]), "shell limits unchanged");
        int FileLimit(bool large)
        {
            using var schema = JsonDocument.Parse(JsonSerializer.Serialize(NativeToolCatalog.DefinitionsFor(false, largeFiles: large)));
            return schema.RootElement.EnumerateArray().Single(t => t.GetProperty("function").GetProperty("name").GetString() == "write_file")
                .GetProperty("function").GetProperty("parameters").GetProperty("properties").GetProperty("content").GetProperty("maxLength").GetInt32();
        }
        Check(FileLimit(false) == 12000 && FileLimit(true) == NativeToolCatalog.MaximumFileText, "provider schema follows negotiated client capability");
        using var runtime = new Aurora.Tools.NativeToolRuntime(Path.Combine(root, "runtime"));
        var result = await runtime.ExecuteAsync("生成SVG动画", call, default);
        var file = Path.Combine(runtime.Workspace, "pelican.svg");
        Check(result.Success && File.ReadAllText(file) == content, "large code file passes exact runtime write/read");
        var denied = await runtime.ExecuteAsync("生成SVG动画", call, default);
        Check(!denied.Success && File.ReadAllText(file) == content, "overwrite false still preserves existing file");
        var edit = new LocalToolCall("code_edit", "edit_file", JsonSerializer.Serialize(new { path = "pelican.svg", old_text = content, new_text = content.Replace('x', 'y') }));
        Reject(() => LocalTools.ValidateCalls([edit], false), "legacy edit cap remains enforced");
        var edited = await runtime.ExecuteAsync("修改SVG动画", edit, default);
        Check(edited.Success && File.ReadAllText(file) == content.Replace('x', 'y'), "large literal edit retains unique-match verification");
        var journalRoot = Path.Combine(root, "journal");
        var journal = new TaskJournal(journalRoot); journal.Start("生成SVG动画"); journal.Before(call); journal.After(result, ""); journal.Set("paused");
        var restored = new TaskJournal(journalRoot);
        Check(restored.Warning.Length == 0 && restored.Current?.Steps.Single().Call == call, "large code checkpoint survives restart without truncation");
        if (liveResponse is not null)
        {
            using var response = JsonDocument.Parse(File.ReadAllText(liveResponse));
            var calls = response.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("tool_calls");
            var parsed = LocalTools.Parse(calls);
            Check(parsed is [{ Name: "write_file" }], "actual provider SVG response now validates without executing it");
            Reject(() => LocalTools.Parse(calls, false), "actual provider SVG reproduces original legacy-cap rejection");
        }
        using var provider = new CodeProvider(call);
        var options = new GatewayOptions(Path.Combine(root, "gateway"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/"));
        await using var app = Aurora.Gateway.Program.Build(options, upstream: provider);
        app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
        try
        {
            var issued = app.Services.GetRequiredService<TokenLedger>().Issue(new("large code fixture", 10000000, 1, ["pro"]));
            using var http = new HttpClient(); var client = new GatewayClient(http, new(app.Urls.Single()), issued.Token);
            var request = new GatewayRequest("生成SVG动画", "pro", DesktopState.Initial, new(0, 0, 1600, 1000), "[]", "", "", [],
                LocalToolsAvailable: true, NativeToolsAvailable: true, TaskExecutionAvailable: true, LargeFileToolsAvailable: true);
            Check(!JsonSerializer.Serialize(request with { LargeFileToolsAvailable = false }, JsonData.Options).Contains("large_file_tools_available"),
                "legacy requests omit new capability field");
            var reply = await client.PlanAsync(request, default, _ => { });
            Check(reply.ToolCalls is [{ Name: "write_file" }] && provider.LargeSchema, "HTTP streaming gateway returns full large file call to capable client");
            try { await client.PlanAsync(request with { LargeFileToolsAvailable = false }, default, _ => { }); throw new Exception("Expected legacy refusal"); }
            catch (InvalidOperationException error) { Check(error.Message.Contains("工具参数"), "legacy refusal has specific feedback instead of generic plan failure"); }
            Check(!provider.LargeSchema, "old client receives old provider file schema");
            using var loopRuntime = new Aurora.Tools.NativeToolRuntime(Path.Combine(root, "loop-runtime"));
            var planner = new GatewayPlanner(client, Path.Combine(root, "loop-planner"), () => AgentVariant.Pro, tools: loopRuntime);
            var plan = await planner.PlanAsync("生成SVG动画", DesktopState.Initial, request.Screen, default, _ => { });
            Check(plan.Reply == "verified" && File.ReadAllText(Path.Combine(loopRuntime.Workspace, "pelican.svg")) == content,
                "planner advertises capability and completes write/read/final stream loop");
        }
        finally { await app.StopAsync(); }
        File.WriteAllText(Path.Combine(root, "large-code.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks }, JsonData.Options));
    }
    public static async Task Export(string root)
    {
        Directory.CreateDirectory(root);
        using var handler = new Capture(root);
        using var http = new HttpClient(handler);
        var options = new GatewayOptions(Path.Combine(root, "data"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/"));
        using var ledger = new TokenLedger(options.DataDirectory);
        var issued = ledger.Issue(new("isolated Pro fixture", 10000000, 1, ["pro"]));
        using var engine = new GatewayEngine(http, options, ledger);
        var input = new GatewayRequest("帮我用svg画一个鹈鹕骑自行车的动画，画面精致，高质量", "pro", DesktopState.Initial with { Widgets = [] },
            new(0, 0, 1600, 1000), "当前项目目录已存在且为空。请使用项目内文件完成。", "", "", [],
            LocalToolsAvailable: true, NativeToolsAvailable: true, TaskExecutionAvailable: true, WorkToolsAvailable: true,
            UserMemoryAvailable: true, UserMemory: [], Soul: "用中文简洁回答。");
        await engine.PlanAsync(issued.Token, input, default);
    }
    private sealed class Capture(string root) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            File.WriteAllText(Path.Combine(root, "pro-code.json"), await request.Content!.ReadAsStringAsync(cancellation));
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new {
                choices = new[] { new { finish_reason = "stop", message = new { content = "{\"reply\":\"fixture\",\"actions\":[],\"task_complete\":true}" } } },
                usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 }
            }) };
        }
    }
    private sealed class CodeProvider(LocalToolCall call) : HttpMessageHandler
    {
        public bool LargeSchema;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation));
            var root = body.RootElement;
            LargeSchema = root.GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("function").GetProperty("name").GetString() == "write_file")
                .GetProperty("function").GetProperty("parameters").GetProperty("properties").GetProperty("content").GetProperty("maxLength").GetInt32() > 12000;
            var count = root.GetProperty("messages").EnumerateArray().Count(m => m.GetProperty("role").GetString() == "tool");
            var next = count == 0 ? call : new LocalToolCall("code_read", "read_file", "{\"path\":\"pelican.svg\"}");
            object choice = count < 2
                ? new { finish_reason = "tool_calls", message = new { content = (string?)null, tool_calls = new[] { LocalTools.Wire(next) } } }
                : new { finish_reason = "stop", message = new { content = "{\"reply\":\"verified\",\"actions\":[],\"task_complete\":true,\"memory_changes\":[]}" } };
            if (root.GetProperty("stream").GetBoolean())
            {
                var text = count < 2 ? next.Instruction : "{\"reply\":\"verified\",\"actions\":[],\"task_complete\":true,\"memory_changes\":[]}";
                var wire = new StringBuilder();
                for (var offset = 0; offset < text.Length; offset += 4096)
                {
                    var fragment = text.Substring(offset, Math.Min(4096, text.Length - offset));
                    object delta = count < 2 ? new { tool_calls = new[] { new { index = 0, id = next.Id, type = "function", function = new { name = offset == 0 ? next.Name : "", arguments = fragment } } } } : new { content = fragment };
                    wire.Append("data: ").Append(JsonSerializer.Serialize(new { choices = new[] { new { index = 0, delta } } })).Append("\n\n");
                }
                wire.Append("data: ").Append(JsonSerializer.Serialize(new { choices = new[] { new { index = 0, finish_reason = count < 2 ? "tool_calls" : "stop", delta = new { } } }, usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 } })).Append("\n\ndata: [DONE]\n\n");
                return new(HttpStatusCode.OK) { Content = new StringContent(wire.ToString(), Encoding.UTF8, "text/event-stream") };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { choice }, usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 } }) };
        }
    }
}
