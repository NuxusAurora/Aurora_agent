using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

var root = Path.GetFullPath(args[0]);
Directory.CreateDirectory(root);
var provider = new Provider();
await using var gateway = Aurora.Gateway.Program.Build(new(root, TokenLedger.Secret(), "fixture-only-key", new("https://provider.invalid/")), upstream: provider);
gateway.Urls.Clear(); gateway.Urls.Add("http://127.0.0.1:0");
await gateway.StartAsync();
using var http = new HttpClient();
var url = new Uri(gateway.Urls.Single());
var passed = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); passed++; Console.WriteLine("PASS " + name); }
var health = await http.GetFromJsonAsync<JsonElement>(new Uri(url, "health"));
Check(health.GetProperty("platform").GetString() == "macos", "independent Mac health identity");
var ledger = gateway.Services.GetRequiredService<TokenLedger>();
var accounts = gateway.Services.GetRequiredService<AccountStore>();
var quota = ledger.Issue(new("fixture", 1000000, 1, ["light", "pro"]));
accounts.Create(new("fixture_user", "MacFixtureOnly!123", quota.Info.Id));
var login = await AccountProtocol.LoginAsync(http, url, new("fixture_user", "MacFixtureOnly!123"), default);
Check(login.Username == "fixture_user" && AccountProtocol.IsSession(login.AccessToken), "account returns existing session contract");
var client = new GatewayClient(http, url, login.AccessToken);
var plan = await client.PlanAsync(new("读取当前目录", "light", DesktopState.Initial, new(0, 0, 1440, 900), "[]", "Finder", "", [], true, NativeToolsAvailable: true), default);
Check(plan.Plan.Reply == "fixture answer", "Mac gateway completes simulated upstream request");
Check(provider.System.Contains("macOS桌面助手") && provider.System.Contains("run_shell运行/bin/zsh") && !provider.System.Contains("Windows桌面助手") && !provider.System.Contains("Rainmeter"), "server owns Mac system prompt");
Check(provider.ShellDescription.Contains("zsh") && !provider.ShellDescription.Contains("PowerShell"), "Mac native shell schema");
Check(provider.Names.Length == 13 && !provider.Names.Contains("use_local_tools"), "13 named Mac tools without Codex");
Check(ledger.Inspect(login.Quota.Id == quota.Info.Id ? quota.Token : "invalid").UsedTokens == 30, "real ledger settles simulated provider usage");
accounts.Register(new("zero_fixture", "ZeroFixtureOnly!123"), "127.0.0.1");
var zero = accounts.Login(new("zero_fixture", "ZeroFixtureOnly!123"), "127.0.0.1");
Check(zero.Quota.TokenLimit == 0, "registration remains independent zero quota");
await AccountProtocol.LogoutAsync(http, url, login.AccessToken, default);
try { await client.InspectTokenAsync(default); Check(false, "logout"); }
catch (InvalidOperationException) { Check(true, "logout invalidates desktop credential"); }
Check((await http.GetAsync(new Uri(url, "admin/api/status"))).StatusCode != HttpStatusCode.OK, "admin access is not granted by desktop login");
await gateway.StopAsync();
Console.WriteLine($"{passed} independent Mac gateway checks passed.");

sealed class Provider : HttpMessageHandler
{
    public string System = "", ShellDescription = "";
    public string[] Names = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var body = document.RootElement;
        System = body.GetProperty("messages")[0].GetProperty("content").GetString()!;
        var tools = body.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("function")).ToArray();
        Names = tools.Select(t => t.GetProperty("name").GetString()!).ToArray();
        ShellDescription = tools.Single(t => t.GetProperty("name").GetString() == "run_shell").GetProperty("description").GetString()!;
        return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = "stop", message = new { content = JsonSerializer.Serialize(new ActionPlan("fixture answer", []), JsonData.Options) } } }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
    }
}
