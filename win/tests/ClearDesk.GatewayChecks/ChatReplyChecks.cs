using System.Net;
using System.Text;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

// Exports the actual Engine provider body without credentials for separate model evaluation.
internal static class ChatReplyChecks
{
    public static void Verify(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var records = document.RootElement.EnumerateArray().ToArray();
        if (records.Length != 14 || records.Select(value => value.GetProperty("case").GetString()).Distinct().Count() != 14)
            throw new InvalidDataException("Expected fourteen distinct model samples.");
        foreach (var record in records)
        {
            var name = record.GetProperty("case").GetString()!;
            if (record.TryGetProperty("error", out _) || record.GetProperty("tools").GetArrayLength() != 0)
                throw new InvalidDataException(name + ": unexpected error or tool call.");
            var (plan, complete) = GatewayValidation.TaskPlan(record.GetProperty("plan").GetRawText());
            if (name.EndsWith("-explicit", StringComparison.Ordinal))
            {
                if (plan.Actions is not [{ Kind: "set_clock_count", Count: 1 }] || plan.Reply.Length != 0)
                    throw new InvalidDataException(name + ": explicit clock request was not preserved.");
            }
            else
            {
                if (plan.Actions.Length != 0 || !complete || string.IsNullOrWhiteSpace(plan.Reply))
                    throw new InvalidDataException(name + ": answered conversation left an operation or unfinished task.");
                if (name.EndsWith("-morning", StringComparison.Ordinal) && plan.Reply != "早上好，指挥官。")
                    throw new InvalidDataException(name + ": greeting expanded beyond the requested reply.");
                if (new[] { "需要我", "要我帮", "告诉我就", "想让我" }.Any(plan.Reply.Contains))
                    throw new InvalidDataException(name + ": unsolicited operation invitation.");
                if (!name.EndsWith("-advice", StringComparison.Ordinal) && new[] { "底栏", "组件", "桌面", "任务" }.Any(plan.Reply.Contains))
                    throw new InvalidDataException(name + ": unrelated desktop/task report.");
            }
            Console.WriteLine("PASS actual model " + name);
        }
        Console.WriteLine("14 actual provider samples passed; operation plans validated but not executed.");
    }

    public static async Task ExportAsync(string directory)
    {
        directory = Path.GetFullPath(directory); Directory.CreateDirectory(directory);
        using var handler = new CaptureHandler(); using var http = new HttpClient(handler);
        var options = new GatewayOptions(Path.Combine(directory, "fixture-data"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/"));
        using var ledger = new TokenLedger(options.DataDirectory);
        var token = ledger.Issue(new("chat policy fixture", 10000000, 1, ["light", "pro"]));
        using var engine = new GatewayEngine(http, options, ledger);
        var cases = new[]
        {
            ("morning", "早上好aurora"), ("thanks", "谢谢你"), ("chat", "今天心情不错"),
            ("question", "一小时有多少分钟？"), ("explicit", "早上好aurora，帮我添加一个时钟"),
            ("advice", "请给我一个整理桌面的建议"), ("history-morning", "早上好 aurora")
        };
        foreach (var variant in new[] { "light", "pro" })
        foreach (var (name, request) in cases)
        {
            var input = new GatewayRequest(request, variant, DesktopState.Initial, new(0, 0, 1600, 1000),
                name == "history-morning" ? "用户曾要求整理桌面；上次任务已完成。Aurora曾问需要调整桌面、整理图标或添加时钟吗？" : "[]",
                "right/normal", "底栏5个入口：Codex、哔哩哔哩、Word、VS Code、网易云音乐；左侧lyrics-1。", DockSettings.AllowedItems,
                LocalToolsAvailable: true, NativeToolsAvailable: true, DesktopCreationAvailable: true,
                TaskExecutionAvailable: true, BrowserToolsAvailable: true, VisualToolsAvailable: true);
            await engine.PlanAsync(token.Token, input, default);
            File.WriteAllText(Path.Combine(directory, variant + "-" + name + ".json"), handler.Body, new UTF8Encoding(false));
        }
        Console.WriteLine("Exported 14 credential-free provider requests from GatewayEngine.");
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public string Body { get; private set; } = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new
            {
                choices = new[] { new { finish_reason = "stop", message = new { content = "{\"reply\":\"fixture\",\"actions\":[],\"task_complete\":true}" } } },
                usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 }
            }), Encoding.UTF8, "application/json") };
        }
    }
}
