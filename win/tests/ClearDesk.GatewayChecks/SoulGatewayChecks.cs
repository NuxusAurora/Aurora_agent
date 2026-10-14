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
        check(!provider.System.Contains("reply只回复“早上好，指挥官。”"), "editable persona is not overridden by the legacy fixed greeting");
        await engine.PlanAsync(token.Token, request with { Soul = "# Aurora\n称呼用户为领航员。" }, default);
        check(provider.System.Contains("领航员") && !provider.System.Contains("船长"), "gateway does not cache one client's previous personality");
        var legacy = request with { Soul = null, UserMemoryAvailable = false, UserMemory = null };
        await engine.PlanAsync(token.Token, legacy, default);
        check(!JsonSerializer.Serialize(legacy, JsonData.Options).Contains("\"soul\"") && !provider.System.Contains("以下soul.md") && provider.System.Contains("reply只回复“早上好，指挥官。”"),
            "legacy clients omit the field and retain their existing greeting contract");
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
        internal string System = ""; internal GatewayRequest? User; internal bool SawTools;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation)); var body = json.RootElement;
            var messages = body.GetProperty("messages"); System = messages[0].GetProperty("content").GetString()!;
            User = JsonSerializer.Deserialize<GatewayRequest>(messages[1].GetProperty("content").GetString()!, JsonData.Options)!;
            SawTools = body.TryGetProperty("tools", out _);
            var content = User.UserMemoryAvailable ? "{\"reply\":\"你好\",\"actions\":[],\"memory_changes\":[]}" : "{\"reply\":\"你好\",\"actions\":[]}";
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = "stop", message = new { content } } }, usage = new { prompt_tokens = 5, completion_tokens = 5, total_tokens = 10 } }) };
        }
    }
}
