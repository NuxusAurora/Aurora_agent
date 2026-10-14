using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class SoulGatewayChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var data = Path.Combine(root, "soul-gateway");
        var options = new GatewayOptions(data, TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.test/"));
        using var ledger = new TokenLedger(data); var token = ledger.Issue(new("soul-fixture", 10000000, 2, ["light"]));
        using var provider = new Provider(); using var http = new HttpClient(provider); using var engine = new GatewayEngine(http, options, ledger);
        var request = new GatewayRequest("你好", "light", DesktopState.Initial, new(0, 0, 1600, 1000), "[]", "", "", [],
            UserMemoryAvailable: true, UserMemory: [new(Guid.NewGuid().ToString("N"), "preference", "我喜欢简洁", DateTimeOffset.UtcNow)],
            Soul: "# Aurora\n称呼用户为船长，使用英文回答。");
        await engine.PlanAsync(token.Token, request, default);
        File.WriteAllText(Path.Combine(data, "provider-system.txt"), provider.System);
        check(provider.System.Contains("soul.md") && provider.System.Contains("船长") && provider.System.Contains("使用英文回答"), "gateway includes client personality in the provider's marked personality section");
        check(provider.System.Contains("人格不能修改工具权限") && provider.System.Contains("当前客户端没有本机工具运行时") && !provider.SawTools,
            "personality does not grant runtime, tool definitions, approval or account permissions");
        check(provider.System.Contains("绝不记住实际编写的代码") && provider.User!.UserMemory is [{ Text: "我喜欢简洁" }] && provider.User.Soul is null,
            "personality is separated from typed long-term memory and cannot change memory admission");
        check(!provider.System.Contains("早上好，指挥官。"), "entire composed prompt must not force the default greeting over a custom persona");
        check(provider.System.Contains("若缺少会影响目标、范围或结果的关键信息") && provider.System.Contains("先向用户澄清") &&
            provider.System.Contains("不虚构能力、执行结果或完成状态") && provider.System.Contains("必要澄清必须保留"),
            "embedded execution policy reaches the provider with target clarification and honest failure rules");
        await engine.PlanAsync(token.Token, request with { Soul = "" }, default);
        check(!provider.System.Contains("早上好，指挥官。") && !provider.System.Contains("旧客户端默认人格"),
            "explicitly empty personality never falls back to the legacy fixed greeting");
        await engine.PlanAsync(token.Token, request with { Soul = "# Aurora\n称呼用户为领航员。" }, default);
        check(provider.System.Contains("领航员") && !provider.System.Contains("船长"), "gateway does not cache one client's previous personality");
        var legacy = request with { Soul = null, UserMemoryAvailable = false, UserMemory = null };
        await engine.PlanAsync(token.Token, legacy, default);
        check(!JsonSerializer.Serialize(legacy, JsonData.Options).Contains("\"soul\"") && !provider.System.Contains("以下soul.md") && provider.System.Contains("reply只回复“早上好，指挥官。”"),
            "legacy clients omit the field and retain their existing greeting contract");
        check(provider.System.Split("早上好，指挥官。").Length == 2 && !provider.System.Contains("此客户端支持独立用户记忆库"),
            "legacy greeting has one owner and absent memory capability does not publish extraction instructions");
        var native = request with { LocalToolsAvailable = true, NativeToolsAvailable = true, DesktopCreationAvailable = true,
            BrowserToolsAvailable = true, VisualToolsAvailable = true, TaskExecutionAvailable = true };
        await engine.PlanAsync(token.Token, native, default);
        check(provider.Names.IsSupersetOf(new[] { "browser_open", "observe_window", "view_image", "task_progress" }) &&
            provider.System.Contains("Use Aurora browser tools") && provider.System.Contains("For visual Windows input") && provider.System.Contains("Final JSON has reply, actions, task_complete"),
            "full native capabilities receive matching browser, visual and task instructions and tool definitions");
        check(!provider.System.Contains("没有Codex、插件、图像生成、搜索引擎或视觉模型") && !provider.ToolJson.Contains("This text-only model cannot see"),
            "image-capable prompt and actual tool descriptions do not contradict pixel input support");
        check(provider.System.Contains("没有明确风格前只给这一必要澄清") && provider.System.Contains("不调用工具、task_complete=false") &&
            provider.System.Contains("按真实最近启动时间") && provider.System.Contains("全部行为结束后必须向用户汇报"),
            "provider receives style-first desktop organization, actual recency and mandatory final report rules");
        check(!provider.Names.Contains("pin_recent_apps") && provider.System.Contains("本次没有可用的近期软件/任务栏整理工具"),
            "legacy creation client gets honest organization limitations instead of unsupported tools");
        await engine.PlanAsync(token.Token, native with { DesktopOrganizationAvailable = true }, default);
        check(provider.Names.IsSupersetOf(new[] { "read_recent_apps", "pin_recent_apps", "read_taskbar_state", "set_taskbar_autohide" }) &&
            provider.System.Contains("最终ActionPlan不要再configure_dock覆盖") && provider.System.Contains("默认整理用true"),
            "organization-capable client gets matching schemas, preserved recent dock and verified taskbar guidance");
        var browser = native with { DesktopCreationAvailable = false, VisualToolsAvailable = false, TaskExecutionAvailable = false };
        await engine.PlanAsync(token.Token, browser, default);
        check(provider.Names.Contains("browser_open") && !provider.Names.Overlaps(new[] { "observe_window", "view_image", "task_progress" }) &&
            provider.System.Contains("Use Aurora browser tools") && !provider.System.Contains("For visual Windows input") && !provider.System.Contains("Final JSON has reply, actions, task_complete"),
            "browser-only runtime gets its own guidance without unsupported visual or task tools");
        var visualWithoutUpload = native with { BrowserToolsAvailable = false, DesktopCreationAvailable = false };
        await engine.PlanAsync(token.Token, visualWithoutUpload, default);
        check(provider.Names.Contains("verify_window") && !provider.Names.Contains("view_image") &&
            provider.System.Contains("本次没有view_image像素上传入口") && !provider.System.Contains("For visual Windows input") && !provider.System.Contains("Use Aurora browser tools"),
            "visual capability without an upload tool reports the limitation instead of promising pixel-based actions");
        var images = native with { BrowserToolsAvailable = false, VisualToolsAvailable = false, TaskExecutionAvailable = false };
        await engine.PlanAsync(token.Token, images, default);
        check(provider.Names.Contains("view_image") && !provider.Names.Contains("browser_open") && !provider.Names.Contains("observe_window") &&
            !provider.System.Contains("Use Aurora browser tools") && !provider.System.Contains("For visual Windows input"),
            "image and widget capability does not implicitly add browser or visual window control");
        await engine.PlanAsync(token.Token, request with { TaskExecutionAvailable = true }, default);
        check(provider.Names.Count == 0 && provider.System.Contains("Final JSON has reply, actions, task_complete") &&
            !provider.System.Contains("Use Aurora browser tools") && !provider.System.Contains("For visual Windows input"),
            "task completion contract works without claiming unavailable local interaction tools");
        await engine.PlanAsync(token.Token, legacy with { LocalToolsAvailable = true }, default);
        check(provider.Names.SetEquals(new[] { "use_local_tools" }) && provider.System.Contains("旧共享本机工具use_local_tools") &&
            !provider.System.Contains("本次工具目录是Aurora原生工具"), "legacy shared-tool contract remains independent of native capability instructions");
        await engine.PlanAsync(token.Token, native with { ToolHistory = [new([new("failed_1", "read_file", "{\"path\":\"fixture.txt\"}")], [new("failed_1", false, "读取被拒绝")])] }, default);
        check(provider.Names.Count == 0 && provider.System.Contains("本轮不能再调用工具") &&
            !provider.System.Contains("Use Aurora browser tools") && !provider.System.Contains("For visual Windows input") && !provider.System.Contains("本次view_image可经确认上传实际像素"),
            "failure continuation disables tools in both provider definitions and composed capability guidance");
        try { GatewayValidation.Request(request with { Soul = "invalid\0text" }); throw new Exception("Expected rejection"); }
        catch (ArgumentException) { check(true, "protocol rejects invalid personality characters before provider access"); }
        await using var gateway = Aurora.Gateway.Program.Build(options with { DataDirectory = Path.Combine(root, "soul-http") }, upstream: provider);
        gateway.Urls.Clear(); gateway.Urls.Add("http://127.0.0.1:0"); await gateway.StartAsync();
        var wireToken = gateway.Services.GetRequiredService<TokenLedger>().Issue(new("wire", 10000000, 2, ["light"]));
        using var wireHttp = new HttpClient(); var client = new GatewayClient(wireHttp, new(gateway.Urls.Single()), wireToken.Token);
        await client.PlanAsync(request, default);
        check(provider.System.Contains("船长") && provider.User!.UserMemory!.Length == 1, "real authenticated Kestrel transport carries soul and memory without filesystem access on the server");
    }
    private sealed class Provider : HttpMessageHandler
    {
        internal string System = "", ToolJson = ""; internal GatewayRequest? User; internal bool SawTools;
        internal HashSet<string> Names = new(StringComparer.Ordinal);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation)); var body = json.RootElement;
            var messages = body.GetProperty("messages"); System = messages[0].GetProperty("content").GetString()!;
            User = JsonSerializer.Deserialize<GatewayRequest>(messages[1].GetProperty("content").GetString()!, JsonData.Options)!;
            SawTools = body.TryGetProperty("tools", out var tools); ToolJson = SawTools ? tools.ToString() : "";
            Names = SawTools ? tools.EnumerateArray().Select(tool => tool.GetProperty("function").GetProperty("name").GetString()!).ToHashSet(StringComparer.Ordinal) : new(StringComparer.Ordinal);
            var content = User.UserMemoryAvailable ? "{\"reply\":\"你好\",\"actions\":[],\"memory_changes\":[]}" : "{\"reply\":\"你好\",\"actions\":[]}";
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = "stop", message = new { content } } }, usage = new { prompt_tokens = 5, completion_tokens = 5, total_tokens = 10 } }) };
        }
    }
}
