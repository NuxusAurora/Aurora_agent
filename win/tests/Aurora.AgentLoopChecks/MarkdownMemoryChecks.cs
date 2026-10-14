using System.Net;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class MarkdownMemoryChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        void Reject(Action action, string name)
        {
            try { action(); throw new Exception("Expected rejection: " + name); }
            catch (Exception error) when (error is IOException or InvalidDataException) { check(true, name); }
        }
        var data = Path.Combine(root, "markdown"); Directory.CreateDirectory(data);
        var legacyPath = Path.Combine(data, "memory", "user-memory.json");
        var legacy = new ConversationFile<UserMemoryEntry[]>(legacyPath, "fixture", long.MaxValue, MemoryMarkdown.Valid);
        var entry = new UserMemoryEntry(Guid.NewGuid().ToString("N"), "preference", "我喜欢安静的界面", DateTimeOffset.UtcNow);
        check(legacy.TrySave([entry]), "legacy memory fixture saved"); var legacyBytes = File.ReadAllBytes(legacyPath);
        var store = new UserMemoryStore(data); var memoryPath = Path.Combine(data, "memory.md");
        check(store.Snapshot().Single() == entry && File.ReadAllText(memoryPath).Contains("> 我喜欢安静的界面"), "legacy JSON migrates to readable memory.md retaining identity and timestamp");
        check(File.ReadAllBytes(legacyPath).SequenceEqual(legacyBytes), "migration leaves legacy JSON untouched");
        store.Apply("忘记界面喜好", [new("delete", "preference", "忘记界面喜好", entry.Id)]);
        check(new UserMemoryStore(data).Snapshot().Length == 0, "deleted Markdown memory is never reimported from retained JSON");
        const string manual = "# Aurora 长期记忆\n\n## 喜好\n我喜欢蓝色\n\n## 指令\n以后先回答结果\n";
        File.WriteAllText(memoryPath, manual);
        var edited = store.Snapshot();
        check(edited.Length == 2 && edited[1].Kind == "instruction" && edited[0].Text == "我喜欢蓝色", "running memory store reads manual Markdown edits");
        check(edited[0].Id == new UserMemoryStore(data).Snapshot()[0].Id, "manually added entry has a stable identity before first model write");
        var multiline = entry with { Text = "  我喜欢安静\n## 也喜欢简洁\n " };
        check(MemoryMarkdown.Parse(MemoryMarkdown.Format([multiline])).Single() == multiline, "quoted Markdown preserves multiline quotation, spaces, and heading-like content");
        File.WriteAllText(memoryPath, manual.Replace("蓝色", "绿色"));
        Reject(() => store.Apply("我喜欢红色", [new("upsert", "preference", "我喜欢红色")]), "in-flight model memory write cannot overwrite a manual edit");
        check(File.ReadAllText(memoryPath).Contains("绿色") && !File.ReadAllText(memoryPath).Contains("红色"), "conflict preserves the human-edited file");
        store.Snapshot(); store.Apply("我喜欢红色", [new("upsert", "preference", "我喜欢红色")]);
        check(new UserMemoryStore(data).Snapshot().Length == 3, "retry incorporates manual entries before adding new memory");
        check(File.Exists(memoryPath + ".bak") && !Directory.GetFiles(data, "*.tmp").Any(), "atomic memory write retains backup and releases temporary file");
        var beforeDamage = File.ReadAllText(memoryPath + ".bak"); File.WriteAllText(memoryPath, "broken");
        var backup = store.Snapshot();
        check(backup.Length == 2 && store.Warning.Contains("备份恢复") && Directory.GetFiles(data, "memory.md.unreadable-*").Length == 1,
            "malformed Markdown is preserved and validated backup is reported");
        store.Snapshot(); check(Directory.GetFiles(data, "memory.md.unreadable-*").Length == 1, "repeated reads do not create duplicate damaged-file copies");
        store.Apply("我喜欢白色", [new("upsert", "preference", "我喜欢白色")]);
        check(File.ReadAllText(memoryPath + ".bak") == beforeDamage && new UserMemoryStore(data).Snapshot().Length == 3,
            "saving recovered memory preserves the last valid backup rather than rotating the damaged original into it");
        var invalid = Path.Combine(root, "markdown-invalid"); Directory.CreateDirectory(invalid);
        File.WriteAllText(Path.Combine(invalid, "memory.md"), "broken");
        Reject(() => new UserMemoryStore(invalid).Snapshot(), "unrecoverable Markdown blocks a model request rather than sending empty memory");
        foreach (var bad in new[] { "# Aurora 长期记忆\n## 喜好\n密码是example123", "# Aurora 长期记忆\n## 喜好\n```js\nprint('x')\n```", MemoryMarkdown.Format([entry]) + MemoryMarkdown.Format([entry])["# Aurora 长期记忆\n".Length..] })
            Reject(() => MemoryMarkdown.Parse(bad), "manual memory rejects credentials, code, or duplicate identity");
        var soul = new SoulStore(data); var defaultSoul = soul.Snapshot(); var soulPath = Path.Combine(data, "soul.md");
        check(defaultSoul.Contains("指挥官") && File.ReadAllText(soulPath) == defaultSoul, "soul.md is initialized with existing Aurora personality");
        File.WriteAllText(soulPath, "# 人格\n请称呼我为船长，回答用英文。");
        check(soul.Snapshot().Contains("船长") && new SoulStore(data).Snapshot() == soul.Snapshot(), "personality hot edits survive restart without model-authored writes");
        File.WriteAllText(soulPath, ""); check(soul.Snapshot() == "", "an intentionally empty personality file is respected");
        File.WriteAllBytes(soulPath, [0xff]);
        Reject(() => soul.Snapshot(), "invalid UTF-8 personality blocks the request without silently restoring default");
        File.WriteAllText(soulPath + ".bak", defaultSoul);
        check(soul.Snapshot() == defaultSoul && soul.Warning.Contains("备份恢复"), "personality backup recovery is explicit");
        File.WriteAllText(soulPath, "# 人格\n称呼用户为船长。"); File.WriteAllText(memoryPath, beforeDamage);
        using var handler = new SnapshotHandler(data); using var http = new HttpClient(handler);
        var planner = new GatewayPlanner(new(http, new("https://gateway.test/"), "synthetic"), data, () => AgentVariant.Light);
        await planner.PlanAsync("你好", DesktopState.Initial, new(0, 0, 1600, 1000), default);
        check(handler.Last!.Soul!.Contains("船长") && handler.Last.UserMemory!.Length == 2, "planner transports personality and Markdown memory as separate request snapshots");
        File.WriteAllText(soulPath, "# 人格\n称呼用户为领航员。");
        await planner.PlanAsync("你好", DesktopState.Initial, new(0, 0, 1600, 1000), default);
        check(handler.Last!.Soul!.Contains("领航员"), "same planner reads changed personality on the next request");
        handler.EditMemory = true;
        try { await planner.PlanAsync("我喜欢红色", DesktopState.Initial, new(0, 0, 1600, 1000), default); throw new Exception("Expected conflict"); }
        catch (IOException) { check(File.ReadAllText(memoryPath).Contains("紫色"), "end-to-end late memory response preserves an edit made while HTTP was in flight"); }
        File.WriteAllText(memoryPath, "broken"); File.Delete(memoryPath + ".bak"); var calls = handler.Calls;
        try { await planner.PlanAsync("你好", DesktopState.Initial, new(0, 0, 1600, 1000), default); throw new Exception("Expected corrupt-file failure"); }
        catch (IOException) { check(handler.Calls == calls, "corrupt memory is rejected before making a paid HTTP request"); }
    }
    private sealed class SnapshotHandler(string data) : HttpMessageHandler
    {
        internal GatewayRequest? Last; internal bool EditMemory; internal int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Calls++; Last = JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation), JsonData.Options)!;
            if (EditMemory) File.WriteAllText(Path.Combine(data, "memory.md"), "# Aurora 长期记忆\n## 喜好\n我喜欢紫色\n");
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new GatewayReply(new("你好", []), 0, TaskComplete: true,
                MemoryChanges: EditMemory ? [new("upsert", "preference", "我喜欢红色")] : null), JsonData.Options), Encoding.UTF8, "application/json") };
        }
    }
}
