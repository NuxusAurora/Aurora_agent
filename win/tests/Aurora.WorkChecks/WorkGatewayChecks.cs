using System.Net;
using System.Text.Json;
using Aurora.Work;
using Aurora.Tools;
using ClearDesk.Desktop;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Aurora.Gateway;
using Microsoft.Extensions.DependencyInjection;

internal static class WorkGatewayChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var provider = new Provider();
        await using var gateway = Aurora.Gateway.Program.Build(new(Path.Combine(root, "gateway"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.test/")), upstream: provider);
        gateway.Urls.Add("http://127.0.0.1:0"); await gateway.StartAsync();
        var token = gateway.Services.GetRequiredService<TokenLedger>().Issue(new("work-check", 100000, 1, ["pro", "light"])).Token;
        using var http = new HttpClient(new Trace());
        var data = Path.Combine(root, "loop");
        var work = new WorkWorkspace(data);
        using var runtime = new NativeToolRuntime(data, work: work);
        var planner = new GatewayPlanner(new(http, new(gateway.Urls.Single()), token), data, () => AgentVariant.Pro, tools: runtime, displayName: () => "Jacky");
        var reply = await planner.PlanAsync("制作验收Word报告", DesktopState.Initial, new(0, 0, 1600, 1000), default);
        planner.ReportExecution("制作验收Word报告", true, reply.Reply);
        check(reply.Reply == "已交付验收报告" && work.Snapshot?.Status == "completed" && work.Snapshot.Artifacts.Single().Reviewed, "real HTTP Gateway -> named tools -> actual Word -> reviewed goal completion");
        check(provider.SawWork && provider.SawPrompt, "gateway advertises Pro schemas and work instructions");
        check(provider.SawNickname, "nickname reaches provider as bounded personality data without credential fields");
        provider.FalseSuccess = true;
        var incomplete = new GatewayPlanner(new(http, new(gateway.Urls.Single()), token), Path.Combine(root, "false"), () => AgentVariant.Pro, tools: runtime);
        try { await incomplete.PlanAsync("制作未完成报告", DesktopState.Initial, new(0, 0, 1600, 1000), default); check(false, "false success rejected"); }
        catch (InvalidOperationException) { check(true, "provider success with missing files is rejected locally"); }
        var legacy = new GatewayRequest("普通问题", "light", DesktopState.Initial, new(0, 0, 1600, 1000), "[]", "", "", [], true, NativeToolsAvailable: true, TaskExecutionAvailable: true);
        try { GatewayValidation.Request(legacy with { WorkToolsAvailable = true }); check(false, "Light mismatch"); }
        catch (ArgumentException) { check(true, "Light cannot declare work capability"); }
    }
    private sealed class Provider : HttpMessageHandler
    {
        internal bool SawWork, SawPrompt, SawNickname, FalseSuccess;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/models")) return new(HttpStatusCode.OK) { Content = new StringContent("{\"data\":[{\"id\":\"deepseek-flash\",\"context_window\":1000000,\"max_output_tokens\":32768}]}") };
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var messages = body.RootElement.GetProperty("messages");
            SawWork |= body.RootElement.GetProperty("tools").ToString().Contains("create_office");
            SawPrompt |= messages[0].GetProperty("content").GetString()!.Contains("Aurora-pro工作流程");
            SawNickname |= messages[0].GetProperty("content").GetString()!.Contains("昵称JSON：\"Jacky\"");
            var progress = messages.EnumerateArray().Count(m => m.GetProperty("role").GetString() == "tool");
            Console.WriteLine("FIXTURE provider round " + progress);
            string? name = null; object? arguments = null;
            switch (progress)
            {
                case 0: name = "work_define"; arguments = new { definition = JsonSerializer.Serialize(new { summary = "验收Word报告", stages = new[] { "制作与检查" }, deliverables = new[] { new { name = "验收报告", format = "docx", required_text = new[] { "真实数据" } } } }) }; break;
                case 1 when !FalseSuccess: name = "create_office"; arguments = new { name = "验收报告", file_name = "report.docx", content = JsonSerializer.Serialize(new { title = "验收报告", blocks = new[] { new { kind = "paragraph", text = "真实数据：本次使用隔离样本。" } } }) }; break;
                case 2 when !FalseSuccess: name = "inspect_artifact"; arguments = new { artifact = Artifact(messages), start = 0, count = 80 }; break;
                case 3 when !FalseSuccess: name = "review_artifact"; arguments = new { artifact = Artifact(messages) }; break;
                case 4 when !FalseSuccess: name = "work_stage"; arguments = new { stage = 0, status = "done", note = "文件已重开核对" }; break;
            }
            object reply = name is null ? new { content = "{\"reply\":\"已交付验收报告\",\"actions\":[],\"task_complete\":true}" } :
                new { tool_calls = new[] { new { id = "step" + progress, type = "function", function = new { name, arguments = JsonSerializer.Serialize(arguments) } } } };
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = name is null ? "stop" : "tool_calls", message = reply } }, usage = new { prompt_tokens = 10, completion_tokens = 10, total_tokens = 20 } })) };
        }
        private static string Artifact(JsonElement messages)
        {
            foreach (var m in messages.EnumerateArray().Where(m => m.GetProperty("role").GetString() == "tool"))
            {
                using var content = JsonDocument.Parse(m.GetProperty("content").GetString()!);
                if (content.RootElement.TryGetProperty("output", out var output))
                {
                    var text = output.GetString()!;
                    if (!text.StartsWith('{')) continue;
                    using var nested = JsonDocument.Parse(text);
                    if (nested.RootElement.TryGetProperty("id", out var id) && nested.RootElement.TryGetProperty("file_name", out _)) return id.GetString()!;
                }
            }
            throw new Exception("Missing artifact tool result");
        }
    }
    private sealed class Trace : DelegatingHandler
    {
        internal Trace() : base(new HttpClientHandler()) { }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var response = await base.SendAsync(request, token);
            if (!response.IsSuccessStatusCode) Console.WriteLine("FIXTURE gateway " + (int)response.StatusCode + " " + await response.Content.ReadAsStringAsync(token));
            return response;
        }
    }
}
