using System.Net;
using System.Text;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

internal static class ConversationContinuityChecks
{
    public static async Task Live(string settingsRoot, string directory)
    {
        Directory.CreateDirectory(directory);
        var settings = ClearDesk.Desktop.GatewaySettings.Load(settingsRoot) ?? throw new Exception("No gateway settings.");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        var client = new GatewayClient(http, settings.Endpoint, settings.Token);
        var screen = new ScreenArea(0, 0, 1600, 1000);
        var state = Actions.Apply(DesktopState.Initial, new("create_widget", Document: new("冒泡排序", "<p>冒泡排序</p>", 360, 240)), screen);
        var history = JsonSerializer.Serialize(new[] { new { request = "帮我移除小组件", reply = "1. 歌词；2. 冒泡排序。要移除哪一个？", planned_actions = "[]", outcome = "等待用户选择。", pending = false } });
        var records = new List<object>();
        foreach (var text in new[] { "冒泡排序", "冒泡排序", "第二个", "算了，不删了", "一小时有多少分钟？" })
        {
            var input = new GatewayRequest(text, "light", state, screen, history, "right/normal", "", DockSettings.AllowedItems,
                LocalToolsAvailable: true, NativeToolsAvailable: true, DesktopCreationAvailable: true, TaskExecutionAvailable: true,
                UserMemoryAvailable: true, UserMemory: [], Soul: "使用中文简洁回答。");
            var reply = await client.PlanAsync(input, default);
            var removal = text is "冒泡排序" or "第二个";
            var passed = reply.ToolCalls is null && (removal ? reply.Plan.Actions is [{Kind: "remove_widget", Target: "custom-1"}] : reply.Plan.Actions.Length == 0 && reply.Plan.Reply.Length > 0);
            // Apply only to isolated in-memory state: no controller, host, files or actual desktop.
            if (passed && removal) passed = !Actions.Apply(state, reply.Plan.Actions[0], screen).Widgets.Any(widget => widget.Id == "custom-1");
            records.Add(new { request = text, passed, reply.Plan, reply.UsedTokens });
            File.WriteAllText(Path.Combine(directory, "live-gateway.json"), JsonSerializer.Serialize(records, JsonData.Options));
            Require(passed, "deployed gateway continuity: " + text);
        }
    }
    public static async Task Run(string directory, bool export = false)
    {
        Directory.CreateDirectory(directory);
        using var capture = new Capture(); using var http = new HttpClient(capture);
        var options = new GatewayOptions(Path.Combine(directory, "data"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/"));
        using var ledger = new TokenLedger(options.DataDirectory);
        var token = ledger.Issue(new("continuity fixture", 100000000, 1, ["light", "pro"]));
        using var engine = new GatewayEngine(http, options, ledger);
        string Turn(string request, string reply, string outcome, bool pending = false) => JsonSerializer.Serialize(new { request, reply, planned_actions = "[]", outcome, pending });
        var first = Turn("帮我移除小组件", "要移除歌词组件还是冒泡排序组件？", "已询问，等待用户选择。");
        var cases = new[] {
            ("remove", "冒泡排序", "[" + first + "," + Turn("冒泡排序", "", "请求已接收，执行结果尚未确认。", true) + "]\n持久任务目标：冒泡排序"),
            ("remove-number", "第二个", "[" + Turn("帮我移除小组件", "1. 歌词组件；2. 冒泡排序。要移除哪一个？", "等待用户选择。") + "]"),
            ("cancel", "算了，不删了", "[" + first + "]"),
            ("topic", "一小时有多少分钟？", "[" + first + "]"),
            ("recall", "我刚才说的暗号是什么？", "[" + Turn("这次对话的暗号是蓝鲸七号", "好的。", "已回答") + "]"),
            ("completed", "谢谢", "[" + Turn("删除冒泡排序组件", "", "已移除 custom-1。") + "]"),
            ("new", "一小时有多少分钟？", "[]")
        };
        foreach (var (name, request, conversation) in cases)
        {
            var state = DesktopState.Initial;
            // Use valid desktop objects from the same Core action contract as the app.
            var screen = new ScreenArea(0, 0, 1600, 1000);
            state = Actions.Apply(state, new("set_lyrics_count", Count: 1), screen);
            state = Actions.Apply(state, new("create_widget", Document: new("冒泡排序", "<p>冒泡排序</p>", 360, 240)), screen);
            var input = new GatewayRequest(request, "light", state, screen, conversation, "right/normal", "", DockSettings.AllowedItems,
                LocalToolsAvailable: true, NativeToolsAvailable: true, DesktopCreationAvailable: true, TaskExecutionAvailable: true,
                UserMemoryAvailable: true, UserMemory: [], Soul: "使用中文简洁回答，不主动推荐新任务。");
            await engine.PlanAsync(token.Token, input, default);
            if (export) { File.WriteAllText(Path.Combine(directory, name + ".json"), capture.Body); continue; }
            using var body = JsonDocument.Parse(capture.Body);
            var messages = body.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            if (name == "remove")
            {
                Require(messages.Length == 4, "history is separate user/assistant turns plus one current envelope");
                Require(messages[1].GetProperty("role").GetString() == "user" && messages[1].GetProperty("content").GetString() == "帮我移除小组件", "previous user intent reaches provider verbatim");
                Require(messages[2].GetProperty("role").GetString() == "assistant" && messages[2].GetProperty("content").GetString()!.Contains("要移除"), "clarification reaches provider as assistant turn");
                using var envelope = JsonDocument.Parse(messages[^1].GetProperty("content").GetString()!);
                Require(envelope.RootElement.GetProperty("conversation").GetString()!.Contains("持久任务目标"), "task suffix retained without duplicating pending current turn");
            }
            if (name == "completed") Require(messages[2].GetProperty("content").GetString()!.Contains("已移除 custom-1"), "actual execution evidence survives empty planned reply");
        }
        if (export) { Console.WriteLine("Exported 7 actual Engine provider requests; no credentials."); return; }
        foreach (var legacy in new[] { "legacy history", "[{\"request\":\"incomplete\"}]", "[invalid" })
        {
            await engine.PlanAsync(token.Token, new("你好", "light", DesktopState.Initial, new(0,0,1600,1000), legacy, "", "", [], TaskExecutionAvailable: true), default);
            using var body = JsonDocument.Parse(capture.Body);
            Require(body.RootElement.GetProperty("messages").GetArrayLength() == 2, "unknown legacy context preserves original envelope");
        }
        var submissionInput = new GatewayRequest("删除冒泡排序", "light", DesktopState.Initial, new(0,0,1600,1000), "[]", "", "", [],
            LocalToolsAvailable: true, NativeToolsAvailable: true, TaskExecutionAvailable: true);
        capture.Submission = "{\"reply\":\"\",\"actions\":[{\"kind\":\"remove_widget\",\"target\":\"custom-1\"}],\"task_complete\":true}";
        var submitted = await engine.PlanAsync(token.Token, submissionInput, default);
        Require(submitted.ToolCalls is null && submitted.Plan.Actions is [{Kind: "remove_widget", Target: "custom-1"}], "submission becomes a validated plan, never an executable local tool");
        capture.Mixed = true;
        await Reject(() => engine.PlanAsync(token.Token, submissionInput, default), "submission mixed with actual tools rejected");
        capture.Mixed = false;
        capture.Submission = "{\"reply\":\"\",\"actions\":[{\"kind\":\"shell\"}],\"task_complete\":true}";
        await Reject(() => engine.PlanAsync(token.Token, submissionInput, default), "submission cannot bypass action validation");
        capture.Submission = "{\"reply\":\"伪造成功\",\"actions\":[],\"task_complete\":true}";
        await Reject(() => engine.PlanAsync(token.Token, submissionInput with { Variant = "pro" }, default), "Light submission unavailable to Pro");
        await Reject(() => engine.PlanAsync(token.Token, submissionInput with { ToolHistory = [new([new("r", "read_file", "{\"path\":\"a\"}")], [new("r", false, "denied", FailureKind: "denied")])] }, default), "failed tool cannot bypass stop gate with submission");
        Console.WriteLine("Conversation continuity wire checks passed.");
    }
    private static async Task Reject(Func<Task<GatewayReply>> action, string label)
    { try { await action(); } catch (GatewayFailure) { Require(true, label); return; } throw new Exception(label); }
    private static void Require(bool ok, string label) { if (!ok) throw new Exception(label); Console.WriteLine("PASS " + label); }
    private sealed class Capture : HttpMessageHandler
    {
        public string Body = "";
        public string? Submission;
        public bool Mixed;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            Body = await request.Content!.ReadAsStringAsync(cancellation);
            if (Submission is not null)
            {
                var calls = new List<object> { new { id = "submit_1", type = "function", function = new { name = "submit_plan", arguments = Submission } } };
                if (Mixed) calls.Add(new { id = "read_1", type = "function", function = new { name = "read_file", arguments = "{\"path\":\"a\"}" } });
                return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new {
                    choices = new[] { new { finish_reason = "tool_calls", message = new { tool_calls = calls } } },
                    usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 }
                }), Encoding.UTF8, "application/json") };
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new {
                choices = new[] { new { finish_reason = "stop", message = new { content = "{\"reply\":\"fixture\",\"actions\":[],\"task_complete\":true}" } } },
                usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 }
            }), Encoding.UTF8, "application/json") };
        }
    }
}
