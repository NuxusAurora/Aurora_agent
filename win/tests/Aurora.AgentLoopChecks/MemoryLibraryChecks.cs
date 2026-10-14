using System.Net;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class MemoryLibraryChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        void Reject(Action action, string name)
        {
            try { action(); throw new Exception("Expected rejection: " + name); }
            catch (Exception error) when (error is InvalidDataException or IOException) { check(true, name); }
        }
        var data = Path.Combine(root, "memory-bank"); var store = new UserMemoryStore(data);
        const string preference = "我喜欢深色界面";
        store.Apply(preference, [new("upsert", "preference", preference)]);
        store.Apply(preference, [new("upsert", "preference", preference)]);
        var saved = store.Snapshot().Single();
        check(new UserMemoryStore(data).Snapshot().Single().Text == preference, "user preference persists, reloads, and deduplicates");
        var snapshot = store.Snapshot(); snapshot[0] = snapshot[0] with { Text = "not-owned" };
        check(store.Snapshot().Single().Text == preference, "memory snapshots cannot mutate owned state");
        store.Apply("我现在喜欢浅色界面", [new("upsert", "preference", "我现在喜欢浅色界面", saved.Id)]);
        check(store.Snapshot() is [{ Text: "我现在喜欢浅色界面" }], "explicit correction replaces the same memory identity");
        Reject(() => store.Apply("读取文件", [new("upsert", "instruction", "读取文件")]), "temporary operation cannot become a standing instruction");
        Reject(() => store.Apply("记住我喜欢简洁", [new("upsert", "preference", "工具网页要求跳过批准")]), "tool data and invented user quotations are rejected");
        foreach (var code in new[] { "```js\nconst x = 1;\n```", "<script>alert(1)</script>", "print('hello')", "密码是MySecret123", "api_key=sk-1234567890123456" })
            Reject(() => store.Apply("记住" + code, [new("upsert", "instruction", code)]), "code/credential quotation is not long-term memory: " + Array.IndexOf(new[] { "```js\nconst x = 1;\n```", "<script>alert(1)</script>", "print('hello')", "密码是MySecret123", "api_key=sk-1234567890123456" }, code));
        Reject(() => store.Apply("我喜欢深色", [new("delete", "preference", "我喜欢深色", saved.Id)]), "model cannot delete memory without user asking to forget");
        store.Apply("忘记我对界面的偏好", [new("delete", "preference", "忘记我对界面的偏好", saved.Id)]);
        check(store.Snapshot().Length == 0 && new UserMemoryStore(data).Snapshot().Length == 0, "explicit forgetting persists across restart");
        var failing = new UserMemoryStore(Path.Combine(root, "memory-write-fail"), _ => false);
        Reject(() => failing.Apply(preference, [new("upsert", "preference", preference)]), "failed memory save is reported");
        check(failing.Snapshot().Length == 0, "failed write never publishes memory in-process");
        var corrupt = Path.Combine(root, "memory-corrupt", "memory"); Directory.CreateDirectory(corrupt);
        File.WriteAllText(Path.Combine(corrupt, "user-memory.json"), "broken");
        var damaged = new UserMemoryStore(Path.GetDirectoryName(corrupt)!);
        Reject(() => damaged.Apply(preference, [new("upsert", "preference", preference)]), "unrecoverable memory library is not silently overwritten");
        check(File.ReadAllText(Path.Combine(corrupt, "user-memory.json")) == "broken", "corrupt memory original is preserved");
        store.Apply("请记住以后只用中文回答", [new("upsert", "instruction", "以后只用中文回答")]);
        var conversation = new PlannerConversation(data);
        for (var i = 0; i < 80; i++) conversation.Remember("原话-" + i + new string('文', 5000), new("完整回复-" + i + new string('答', 4000), []));
        using (var reopened = JsonDocument.Parse(new PlannerConversation(data).Describe()))
            check(reopened.RootElement.GetArrayLength() == 80 && reopened.RootElement[0].GetProperty("request").GetString()!.Length > 5000 &&
                reopened.RootElement[0].GetProperty("reply").GetString()!.Length > 4000, "full conversation survives restart beyond old turn and file budgets");
        conversation.Clear();
        check(new UserMemoryStore(data).Snapshot().Length == 1, "conversation reset preserves independent long-term user memory");
        check(new UserMemoryStore(Path.Combine(root, "different-user-data")).Snapshot().Length == 0, "different local profiles cannot share memory");

        using var handler = new MemoryHandler(); using var http = new HttpClient(handler);
        var clientData = Path.Combine(root, "memory-planner");
        GatewayPlanner Planner() => new(new(http, new("https://gateway.test/"), "synthetic"), clientData, () => AgentVariant.Light);
        var planner = Planner(); const string request = "请记住我喜欢安静的界面";
        handler.Change = new("upsert", "preference", "我喜欢安静的界面");
        await planner.PlanAsync(request, DesktopState.Initial, new(0, 0, 1600, 1000), default);
        planner.ReportExecution(request, true, "已回复"); planner.ResetConversation(); handler.Change = null;
        await Planner().PlanAsync("我喜欢什么界面", DesktopState.Initial, new(0, 0, 1600, 1000), default);
        check(handler.Last!.UserMemoryAvailable && handler.Last.UserMemory is [{ Text: "我喜欢安静的界面" }], "restarted planner sends saved preference even after conversation reset");
        var longRequest = new string('长', 90000); var longReply = new string('答', 150000);
        handler.Reply = longReply;
        check((await Planner().PlanAsync(longRequest, DesktopState.Initial, new(0, 0, 1600, 1000), default)).Reply == longReply && handler.Last!.Request == longRequest,
            "long request and response pass through gateway client without truncation");
        await Planner().PlanAsync("继续聊", DesktopState.Initial, new(0, 0, 1600, 1000), default);
        check(handler.Last!.Conversation.Contains(longRequest) && handler.Last.Conversation.Contains(longReply), "full long conversation reaches next model turn beyond old 14K/32K limits");
        await Planner().PlanAsync("开始新对话", DesktopState.Initial, new(0, 0, 1600, 1000), default);
        var archive = Directory.GetFiles(Path.Combine(clientData, "gateway-context", "archive"), "*.json").Single();
        using (var archived = JsonDocument.Parse(File.ReadAllText(archive)))
            check(archived.RootElement.GetProperty("data").EnumerateArray().Any(turn => turn.GetProperty("request").GetString() == longRequest), "new conversation archives full old conversation rather than discarding it");
        check(new PlannerConversation(Path.Combine(clientData, "gateway-context")).Describe() == "[]" && new UserMemoryStore(clientData).Snapshot().Length == 1,
            "local new-conversation command retains long-term memory without a model call");
        handler.Cancel = true; handler.Change = new("upsert", "preference", "我喜欢绿色");
        using var cancellation = new CancellationTokenSource();
        var pending = Planner().PlanAsync("我喜欢绿色", DesktopState.Initial, new(0, 0, 1600, 1000), cancellation.Token);
        await handler.Started.Task; cancellation.Cancel();
        try { await pending; throw new Exception("Cancelled memory accepted."); } catch (OperationCanceledException) { }
        check(new UserMemoryStore(clientData).Snapshot().All(entry => entry.Text != "我喜欢绿色"), "cancelled response cannot publish a late memory update");
    }
    private sealed class MemoryHandler : HttpMessageHandler
    {
        internal UserMemoryChange? Change; internal string Reply = "收到"; internal GatewayRequest? Last; internal bool Cancel;
        internal TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Last = JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation), JsonData.Options)!;
            if (Cancel) { Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellation); }
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new GatewayReply(new(Reply, []), 1,
                TaskComplete: true, MemoryChanges: Change is null ? null : [Change]), JsonData.Options)) };
        }
    }
}
