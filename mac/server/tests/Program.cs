using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

if (args[0] == "--catalog")
{
    File.WriteAllText(args[1], JsonSerializer.Serialize(NativeToolCatalog.DefinitionsFor(true, true, true, true, true), JsonData.Options));
    return;
}
if (args[0] == "--preview")
{
    var previewRoot = Path.GetFullPath(args[1]);
    if (Directory.Exists(previewRoot) && Directory.EnumerateFileSystemEntries(previewRoot).Any()) throw new ArgumentException("界面fixture需要独立空目录。");
    await using var preview = Aurora.Gateway.Program.Build(new(previewRoot, TokenLedger.Secret(), "fixture-only-key", new("https://provider.invalid/")), upstream: new Provider());
    preview.Urls.Clear(); preview.Urls.Add("http://127.0.0.1:5287");
    preview.Services.GetRequiredService<AccountStore>().CreateFirstAdministrator(new("mac_admin_fixture", "MacPreviewOnly!123"));
    Console.WriteLine("UI fixture only: http://127.0.0.1:5287/admin/ ; independent temporary data and simulated provider.");
    await preview.RunAsync(); return;
}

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
Check(provider.System.Contains("macOS桌面助手") && provider.System.Contains("/bin/zsh") && !provider.System.Contains("Windows桌面助手") && !provider.System.Contains("Rainmeter"), "server owns Mac system prompt");
Check(provider.ShellDescription.Contains("zsh") && !provider.ShellDescription.Contains("PowerShell"), "Mac native shell schema");
Check(provider.Names.Length == 14 && !provider.Names.Contains("use_local_tools"), "14 baseline named Mac tools with Accessibility verification and no Codex");
Check(ledger.Inspect(login.Quota.Id == quota.Info.Id ? quota.Token : "invalid").UsedTokens == 30, "real ledger settles simulated provider usage");
var full = new GatewayRequest("创建待办并整理桌面", "light", DesktopState.Initial, new(0, 0, 1440, 900), "[]", "Finder", "", [],
    true, NativeToolsAvailable: true, DesktopCreationAvailable: true, TaskExecutionAvailable: true, BrowserToolsAvailable: true,
    VisualToolsAvailable: true, UserMemoryAvailable: true, UserMemory: [], Soul: "# Aurora\n请用中文。", DesktopOrganizationAvailable: true);
var rich = await client.PlanAsync(full, default);
Check(rich.TaskComplete == true, "Mac accepts final task completion and memory capability contract");
Check(provider.Names.Length == 50 && provider.Names.Contains("browser_verify") && provider.Names.Contains("verify_visual") && provider.Names.Contains("pin_recent_apps"), "full Mac catalog contains all 50 independently executed tools");
Check(provider.System.Contains("系统Dock") && provider.System.Contains("POSIX") && !provider.System.Contains("运行PowerShell") && !provider.System.Contains("隐藏Windows") && !provider.System.Contains("Windows任务栏"), "full prompt uses Mac desktop organization and POSIX boundaries");
Check(provider.Model == "deepseek-flash" && provider.Effort == "low" && provider.Output == 65536, "light uses provider-owned output metadata and low thinking");
await client.PlanAsync(full with { Variant = "pro" }, default);
Check(provider.Model == "deepseek-flash" && provider.Effort == "max", "pro uses max thinking without model guessing");
var activities = new List<string>();
var streamed = await client.PlanAsync(full, default, text => activities.Add(text));
Check(streamed.Plan.Reply == "fixture answer" && streamed.TaskComplete == true, "streaming Mac request returns only a complete validated final plan");
Check(activities.Contains("正在理解你的要求…") && activities.Contains("正在规划下一步…") && activities.Contains("正在检查操作计划…"), "provider SSE yields closed live activity labels");
Check(!string.Join("", activities).Contains("fixture private reasoning"), "private provider reasoning never crosses the progress boundary");
var owner = accounts.AuthenticateDesktop(new("fixture_user", "MacFixtureOnly!123"), "127.0.0.1");
var keys = gateway.Services.GetRequiredService<ApiKeyStore>();
var key = keys.Create(owner, new("Mac fixture"));
using var tokenMessage = new HttpRequestMessage(HttpMethod.Get, new Uri(url, "v1/token-reminder"));
tokenMessage.Headers.Authorization = new("Bearer", key.Key);
using var tokenResponse = await http.SendAsync(tokenMessage);
Check(tokenResponse.IsSuccessStatusCode, "API key reads its owner's real quota reminder");
var reminder = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>();
Check(reminder.GetProperty("reminder_threshold").GetInt64() == 10000, "Mac reminder default is 10000");
using var badPassword = new HttpRequestMessage(HttpMethod.Post, new Uri(url, "v1/recovery/verify-password"));
badPassword.Headers.Authorization = new("Bearer", login.AccessToken); badPassword.Content = JsonContent.Create(new { password = "WrongFixtureOnly!123" });
Check((await http.SendAsync(badPassword)).StatusCode == HttpStatusCode.Unauthorized, "recovery refuses wrong current account password");
using var goodPassword = new HttpRequestMessage(HttpMethod.Post, new Uri(url, "v1/recovery/verify-password"));
goodPassword.Headers.Authorization = new("Bearer", login.AccessToken); goodPassword.Content = JsonContent.Create(new { password = "MacFixtureOnly!123" });
Check((await http.SendAsync(goodPassword)).StatusCode == HttpStatusCode.NoContent, "recovery revalidates current account password");
Check(!File.ReadAllText(Path.Combine(root, "api-keys.json")).Contains(key.Key), "API key is hashed in server persistence");
keys.Revoke(owner, key.Info.Id);
try { _ = keys.Resolve(key.Key); Check(false, "revoked key"); } catch (GatewayFailure) { Check(true, "revoked API key cannot use account quota"); }
var settings = gateway.Services.GetRequiredService<ProviderSettings>();
var revision = settings.Snapshot().Revision;
var connectionUpdate = new ProviderConnectionUpdate("fixture-openai", "Fixture alternate", "https://alternate.fixture/", "fixture-model-secret", "fixture-chat", "openai", ["low", "xhigh"], 100000, 2048);
settings.Update(new(Connections: [connectionUpdate], Light: new("fixture-openai", "low"), Pro: new("fixture-openai", "xhigh"), ExpectedRevision: revision));
Check(settings.Snapshot().Revision == revision + 1, "model route update uses optimistic revision and independent Mac persistence");
Check(!JsonSerializer.Serialize(settings.Status()).Contains("fixture-model-secret"), "provider status never exposes API key");
await client.PlanAsync(full with { Variant = "pro" }, default);
Check(provider.Model == "fixture-chat" && provider.Effort == "xhigh" && provider.Output == 2048 && provider.CompletionField && !provider.Thinking, "configured OpenAI-compatible route uses selected model, effort and output format");
Check(provider.Host == "alternate.fixture", "per-route upstream replaces the default provider without client changes");
try { settings.Update(new(Connections: [connectionUpdate], Light: new("fixture-openai", "low"), Pro: new("fixture-openai", "xhigh"), ExpectedRevision: revision)); Check(false, "stale provider revision"); }
catch (GatewayFailure error) { Check(error.Status == 409, "stale provider revision cannot overwrite new route"); }
try { settings.Candidate(connectionUpdate with { Upstream = "https://different.fixture/", Key = null }); Check(false, "changed upstream secret reuse"); }
catch (ArgumentException) { Check(true, "changed upstream cannot silently reuse an existing secret"); }
var reloaded = new ProviderSettings(new(root, TokenLedger.Secret(), "fixture-only-key", new("https://provider.invalid/")));
Check(reloaded.Snapshot().Connection("pro").Model == "fixture-chat", "configured model route survives independent gateway restart");
var legacyRoot = Path.Combine(root, "legacy-migration"); Directory.CreateDirectory(legacyRoot);
var legacyJson = JsonSerializer.Serialize(new { key = "fixture-only-key", light_model = "old-mac-light", pro_model = "old-mac-pro", updated_at = (DateTimeOffset?)null });
File.WriteAllText(Path.Combine(legacyRoot, "provider.json"), legacyJson);
var legacySettings = new ProviderSettings(new(legacyRoot, TokenLedger.Secret(), null, new("https://provider.invalid/")));
Check(legacySettings.Snapshot().LightModel == "old-mac-light" && legacySettings.Snapshot().ProModel == "old-mac-pro", "Mac legacy migration preserves the models its former gateway actually used");
Check(File.ReadAllText(Path.Combine(legacyRoot, "provider.json")) == legacyJson, "reading legacy Mac routing does not overwrite original configuration");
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
    public string Model = "", Effort = "";
    public long Output;
    public bool CompletionField, Thinking;
    public string Host = "";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith("/models"))
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { data = new[] { new { id = "deepseek-flash", context_window = 1000000, max_output_tokens = 65536 } } }) };
        using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var body = document.RootElement;
        Host = request.RequestUri!.Host;
        Model = body.GetProperty("model").GetString()!; Effort = body.TryGetProperty("reasoning_effort", out var effort) ? effort.GetString()! : "default";
        CompletionField = body.TryGetProperty("max_completion_tokens", out var output); Output = CompletionField ? output.GetInt64() : body.GetProperty("max_tokens").GetInt64(); Thinking = body.TryGetProperty("thinking", out _);
        System = body.GetProperty("messages")[0].GetProperty("content").GetString()!;
        var tools = body.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("function")).ToArray();
        Names = tools.Select(t => t.GetProperty("name").GetString()!).ToArray();
        ShellDescription = tools.Single(t => t.GetProperty("name").GetString() == "run_shell").GetProperty("description").GetString()!;
        using var input = JsonDocument.Parse(body.GetProperty("messages")[1].GetProperty("content").GetString()!);
        var memory = input.RootElement.TryGetProperty("user_memory_available", out var supported) && supported.GetBoolean();
        var content = memory ? JsonSerializer.Serialize(new { reply = "fixture answer", actions = Array.Empty<DesktopAction>(), task_complete = true, memory_changes = Array.Empty<UserMemoryChange>() }, JsonData.Options) : JsonSerializer.Serialize(new ActionPlan("fixture answer", []), JsonData.Options);
        if (body.GetProperty("stream").GetBoolean())
        {
            var first = JsonSerializer.Serialize(new { choices = new[] { new { index = 0, delta = new { reasoning_content = "fixture private reasoning" }, finish_reason = (string?)null } } });
            var text = JsonSerializer.Serialize(new { choices = new[] { new { index = 0, delta = new { content }, finish_reason = "stop" } }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } });
            return new(HttpStatusCode.OK) { Content = new StringContent("data: " + first + "\n\ndata: " + text + "\n\ndata: [DONE]\n\n", global::System.Text.Encoding.UTF8, "text/event-stream") };
        }
        return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = "stop", message = new { content } } }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
    }
}
