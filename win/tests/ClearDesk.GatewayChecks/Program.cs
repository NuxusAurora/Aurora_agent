using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;

if (args is ["--thinking", var thinkingDirectory])
{
    var checks = new List<string>(); Directory.CreateDirectory(thinkingDirectory);
    await ThinkingEffortChecks.Run(thinkingDirectory, (ok, name) => { if (!ok) throw new Exception(name); checks.Add(name); Console.WriteLine("PASS " + name); });
    File.WriteAllText(Path.Combine(thinkingDirectory, "checks.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks })); return;
}
if (args is ["--continuity", var continuityDirectory]) { await ConversationContinuityChecks.Run(continuityDirectory); return; }
if (args is ["--version-report"]) { await ClientVersionReportChecks.Run(); return; }
if (args is ["--live-continuity", var continuitySettings, var continuityEvidence]) { await ConversationContinuityChecks.Live(continuitySettings, continuityEvidence); return; }
if (args is ["--export-continuity", var continuityExport]) { await ConversationContinuityChecks.Run(continuityExport, true); return; }
if (args is ["--login-retention", var retentionDirectory]) { await LoginRetentionChecks.Run(retentionDirectory); return; }
if (args is ["--export-pro-code", var proCodeDirectory]) { await ProCodeChecks.Export(proCodeDirectory); return; }
if (args is ["--large-code", var largeCodeDirectory]) { await ProCodeChecks.Run(largeCodeDirectory); return; }
if (args is ["--edit-recovery", var editDirectory]) { await EditRecoveryChecks.Run(editDirectory); return; }
if (args is ["--ordinary-recovery", var ordinaryDirectory]) { await OrdinaryRecoveryChecks.Run(ordinaryDirectory); return; }
if (args is ["--large-code", var codeDirectory, var providerResponse]) { await ProCodeChecks.Run(codeDirectory, providerResponse); return; }
if (args is ["--space", var spaceDirectory])
{
    var count=0;
    SpaceIdentityChecks.Run(spaceDirectory,(ok,label)=>{if(!ok)throw new Exception(label); count++;Console.WriteLine("PASS "+label);});
    await SpaceIdentityChecks.HttpAsync(spaceDirectory,(ok,label)=>{if(!ok)throw new Exception(label);count++;Console.WriteLine("PASS "+label);});
    Console.WriteLine($"{count} unified space identity checks passed.");return;
}
if (args is ["--portal-sso", var ssoDirectory])
{
    var checks = new List<string>();
    PortalSsoChecks.Run(ssoDirectory, (ok,label) => { if (!ok) throw new Exception(label); checks.Add(label); Console.WriteLine("PASS " + label); });
    await PortalSsoChecks.HttpAsync(ssoDirectory, (ok,label) => { if (!ok) throw new Exception(label); checks.Add(label); Console.WriteLine("PASS " + label); });
    File.WriteAllText(Path.Combine(ssoDirectory,"sso-results.json"),JsonSerializer.Serialize(new { passed=checks.Count,checks }));return;
}
if (args is ["--export-chat-requests", var chatDirectory]) { await ChatReplyChecks.ExportAsync(chatDirectory); return; }
if (args is ["--roles", var roleDirectory])
{
    var count = 0;
    await CreationGatewayChecks.Run(roleDirectory, (ok, label) => { if (!ok) throw new Exception(label); count++; Console.WriteLine("PASS " + label); });
    Console.WriteLine($"{count} role and creation checks passed; mock provider only."); return;
}
if (args is ["--verify-chat-replies", var chatResults]) { ChatReplyChecks.Verify(chatResults); return; }
if (args is ["--streaming", var streamDirectory])
{
    var checks = new List<string>();
    await StreamingChecks.Run(streamDirectory, (ok, label) => { if (!ok) throw new Exception(label); checks.Add(label); Console.WriteLine("PASS " + label); });
    File.WriteAllText(Path.Combine(streamDirectory, "streaming-results.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks }, JsonData.Options));
    return;
}
if (args is ["--prompt", var promptDirectory])
{
    Directory.CreateDirectory(promptDirectory); var checks = new List<string>();
    await SoulGatewayChecks.Run(promptDirectory, (ok, label) => { if (!ok) throw new Exception(label); checks.Add(label); Console.WriteLine("PASS " + label); });
    File.WriteAllText(Path.Combine(promptDirectory, "prompt-results.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks, real_model = false }, JsonData.Options));
    Console.WriteLine($"{checks.Count} prompt checks passed; mock provider only."); return;
}
if (args is ["--api-key-preview", var keyPreview]) { await ApiKeyChecks.RunAsync(keyPreview, (_,_)=>{}, preview:true); return; }
if (args is ["--api-key", var keyDirectory])
{
    var checks = new List<string>();
    await ApiKeyChecks.RunAsync(keyDirectory, (ok,name) => { if (!ok) throw new Exception(name); checks.Add(name); Console.WriteLine("PASS " + name); });
    File.WriteAllText(Path.Combine(keyDirectory,"api-key-results.json"),JsonSerializer.Serialize(new {passed=checks.Count,checks})); return;
}
if (args is ["--settings", var settingsDirectory])
{
    var settings = GatewaySettings.Load(settingsDirectory) ?? throw new Exception("No gateway configuration.");
    using var settingsHttp = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect=false });
    var info=await new GatewayClient(settingsHttp, settings.Endpoint, settings.Token).InspectTokenAsync(default);
    Console.WriteLine("PASS Windows DPAPI token authenticates against deployed gateway; ID="+info.Id);
    return;
}
if (args.Length == 2 && args[0] == "--browser-preview")
{
    var directory = args[1]; Directory.CreateDirectory(directory);
    await using var preview = Aurora.Gateway.Program.Build(new(directory, TokenLedger.Secret(), null, new("https://provider.invalid/")));
    preview.Urls.Clear(); preview.Urls.Add("http://127.0.0.1:0");
    var quota = preview.Services.GetRequiredService<TokenLedger>().Issue(new("浏览器验收额度",100000,90,["light","pro"]));
    preview.Services.GetRequiredService<AccountStore>().Create(new("preview_user", "PreviewFixture!234", quota.Info.Id));
    await preview.StartAsync();
    using var browserPreviewHttp = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(15) };
    File.WriteAllText(Path.Combine(directory, "endpoint.txt"), preview.Urls.Single());
    try
    {
        var reply = await BrowserAccountLogin.LoginAsync(browserPreviewHttp, new(preview.Urls.Single()), default,
            uri => File.WriteAllText(Path.Combine(directory, "auth-url.txt"), uri.AbsoluteUri));
        File.WriteAllText(Path.Combine(directory, "browser-result.json"), JsonSerializer.Serialize(new { reply.Username, reply.ExpiresAt, quota_id = reply.Quota.Id, returned = true }, JsonData.Options));
    }
    catch (Exception error) { File.WriteAllText(Path.Combine(directory,"browser-error.txt"), error.GetType().Name); }
    await preview.WaitForShutdownAsync(); return;
}
if (args.Length == 2 && args[0] is "--site-preview" or "--setup-preview")
{
    var previewDirectory = args[1]; var setupPreview = args[0] == "--setup-preview";
    Directory.CreateDirectory(previewDirectory);
    var options = new GatewayOptions(previewDirectory, TokenLedger.Secret(), null, new Uri("https://provider.invalid/"));
    await using var preview = Aurora.Gateway.Program.Build(options);
    preview.Urls.Clear(); preview.Urls.Add("http://127.0.0.1:0");
    var quota = preview.Services.GetRequiredService<TokenLedger>().Issue(new("网站验收额度",1000000,90,["light","pro"]));
    if (!setupPreview)
    {
        preview.Services.GetRequiredService<AccountStore>().Create(new("preview_user", "PreviewFixture!234", quota.Info.Id, Administrator: true));
        preview.Services.GetRequiredService<AccountStore>().Create(new("website_only", "WebsiteFixture!234", Administrator: true));
    }
    _ = preview.Services.GetRequiredService<TokenLedger>().Issue(new("可分配验收额度",1000000,90,["light","pro"]));
    preview.MapGet("/test-login", (AdminAccess access) => Results.Redirect(setupPreview ? "/admin/#setup=" + JsonSerializer.SerializeToElement(access.Ticket()).GetProperty("ticket").GetString() : "/admin/"));
    await preview.StartAsync(); File.WriteAllText(Path.Combine(previewDirectory,"site-url.txt"),preview.Urls.Single()+"/test-login");
    await preview.WaitForShutdownAsync(); return;
}
if (args is ["--model-routing", var modelsRoot]) { await ModelRoutingChecks.Run(modelsRoot, (ok, label) => { if (!ok) throw new Exception(label); Console.WriteLine("PASS " + label); }); return; }
if (args is ["--model-routing-preview", var modelsPreview]) { await ModelRoutingChecks.Preview(modelsPreview); return; }
var root = Path.GetFullPath(args.Single());
Directory.CreateDirectory(root);
var passed = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception(label); passed.Add(label); Console.WriteLine("PASS " + label); }
async Task Status(Func<Task> action, string label)
{
    try { await action(); throw new Exception("Expected rejection: " + label); }
    catch (Exception error) when (error is InvalidOperationException or GatewayFailure or ArgumentException or IOException or TimeoutException) { Check(true, label); }
}
var clock = new MutableClock();
await SharedToolChecks.RunAsync(root, Check);
await MemoryGatewayChecks.Run(root, Check);
await SoulGatewayChecks.Run(root, Check);
await NativeToolChecks.RunAsync(root, Check);
await AccountChecks.RunAsync(root, Check);
await AdminPasswordChecks.RunAsync(root, Check);
await BrowserLoginChecks.RunAsync(root, Check);
await RegistrationChecks.RunAsync(root, Check);
await ApiKeyChecks.RunAsync(root, Check);
await TokenReminderChecks.RunAsync(root, Check);
var ledgerPath = Path.Combine(root, "ledger-unit");
IssuedToken durable;
using (var ledger = new TokenLedger(ledgerPath, clock))
{
    durable = ledger.Issue(new("self", 100000, 1, ["light", "pro"]));
    Check(durable.Token.Length == 50 && durable.Token.StartsWith("aurora_"), "secure token format");
    Check(!File.ReadAllText(Path.Combine(ledgerPath, "tokens.json")).Contains(durable.Token), "ledger contains no raw bearer token");
    await Status(() => Task.Run(() => new TokenLedger(ledgerPath).Dispose()), "single process ledger lease");
    await Status(() => Task.Run(() => ledger.Inspect("aurora_invalid")), "invalid token rejected");
    var reservation = ledger.Reserve(durable.Token, "light", 1000);
    await Status(() => Task.Run(() => ledger.Reserve(durable.Token, "light", 1000)), "one in-flight request per token");
    ledger.Settle(reservation, 25);
    Check(ledger.Inspect(durable.Token).UsedTokens == 25, "settlement uses provider usage");
    var limited = ledger.Issue(new("limited", 5, 90, ["light"]));
    await Status(() => Task.Run(() => ledger.Reserve(limited.Token, "pro", 1)), "variant permission enforced");
    await Status(() => Task.Run(() => ledger.Reserve(limited.Token, "light", 6)), "quota enforced before upstream");
    ledger.Revoke(limited.Info.Id);
    await Status(() => Task.Run(() => ledger.Inspect(limited.Token)), "revoked token rejected");
    var expiring = ledger.Issue(new("expired", 100, 1, ["light"]));
    clock.Now += TimeSpan.FromDays(2);
    await Status(() => Task.Run(() => ledger.Inspect(expiring.Token)), "expired token rejected");
    clock.Now -= TimeSpan.FromDays(2);
    var parallel = ledger.Issue(new("parallel",1000,90,["light"]));
    var contenders = await Task.WhenAll(Enumerable.Range(0,20).Select(_=>Task.Run(()=>
    {
        try { return ledger.Reserve(parallel.Token,"light",100); }
        catch (GatewayFailure failure) when (failure.Status==429) { return null; }
    })));
    Check(contenders.Count(item=>item is not null)==1,"concurrent reservations cannot overspend or duplicate");
    ledger.Settle(contenders.Single(item=>item is not null)!,0);
    _ = ledger.Reserve(durable.Token, "pro", 200);
}
using (var restored = new TokenLedger(ledgerPath, clock))
{
    Check(restored.Inspect(durable.Token).UsedTokens == 225 && restored.Inspect(durable.Token).ReservedTokens == 0, "restart charges uncertain in-flight usage without replay");
    for (var i = 0; i < 30; i++) restored.Settle(restored.Reserve(durable.Token, "light", 1), 0);
    await Status(() => Task.Run(() => restored.Reserve(durable.Token, "light", 1)), "per-token rate limit");
    clock.Now += TimeSpan.FromMinutes(1);
    restored.Settle(restored.Reserve(durable.Token, "light", 1), 0);
    Check(true, "rate limit expires by clock");
}
await Status(() => Task.Run(() => GatewayValidation.Endpoint("http://111.229.103.70:5284")), "remote plaintext client endpoint rejected");
await Status(() => Task.Run(() => GatewayValidation.Endpoint("https://user:secret@example.com/")), "endpoint credentials rejected");

var fakeBuilder = WebApplication.CreateBuilder();
fakeBuilder.Logging.ClearProviders(); fakeBuilder.WebHost.UseUrls("http://127.0.0.1:0");
await using var fake = fakeBuilder.Build();
string mode = "ok", seenModel = "", seenConversation = "", seenSystem = "";
int providerCalls = 0;
var providerSecret = TokenLedger.Secret();
fake.MapGet("/models", () => Results.Json(new { data = new[] { new { id = "deepseek-flash", context_window = 1048576, max_output_tokens = 16384 } } }));
fake.MapPost("/chat/completions", async (Microsoft.AspNetCore.Http.HttpContext context) =>
{
    Interlocked.Increment(ref providerCalls);
    using var body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
    seenModel = body.RootElement.GetProperty("model").GetString()!;
    seenSystem = body.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
    var providerMessages = body.RootElement.GetProperty("messages");
    var data = providerMessages[providerMessages.GetArrayLength() - 1].GetProperty("content").GetString()!;
    _ = JsonSerializer.Deserialize<GatewayRequest>(data, JsonData.Options)!;
    seenConversation = string.Join("\n", providerMessages.EnumerateArray().Skip(1).Select(value => value.GetProperty("content").GetString()));
    if (context.Request.Headers.Authorization != "Bearer " + providerSecret) throw new Exception("wrong upstream key");
    if (mode == "delay") await Task.Delay(10000, context.RequestAborted);
    if (mode == "error") { context.Response.StatusCode = 401; await context.Response.WriteAsync(providerSecret); return; }
    var content = mode == "invalid" ? "{not json}" : mode == "shell" ? "{\"reply\":\"\",\"actions\":[{\"kind\":\"shell\"}]}" :
        JsonSerializer.Serialize(new ActionPlan("", [new("set_cat_count", Count: 1)]), JsonData.Options);
    await context.Response.WriteAsJsonAsync(new
    {
        choices = new[] { new { finish_reason = mode == "truncated" ? "length" : "stop", message = new { content } } },
        usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = mode == "bad_usage" ? -1 : 30 }
    });
});
await fake.StartAsync();
var fakeEndpoint = new Uri(fake.Urls.Single());
var admin = TokenLedger.Secret();
var gatewayData = Path.Combine(root, "http-ledger");
await using var gateway = Aurora.Gateway.Program.Build(new(gatewayData, admin, providerSecret, fakeEndpoint));
gateway.Urls.Clear(); gateway.Urls.Add("http://127.0.0.1:0"); await gateway.StartAsync();
var endpoint = new Uri(gateway.Urls.Single());
using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }) { BaseAddress = endpoint };
async Task<HttpResponseMessage> Send(HttpMethod method, string path, string bearer, object? body = null)
{
    using var message = new HttpRequestMessage(method, path);
    message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
    if (body is not null) message.Content = JsonContent.Create(body, body.GetType(), options: JsonData.Options);
    return await http.SendAsync(message);
}
async Task<HttpStatusCode> Code(HttpMethod method, string path, string bearer, object? body = null)
{ using var response = await Send(method, path, bearer, body); return response.StatusCode; }
Check(await Code(HttpMethod.Get, "admin/tokens", "wrong") == HttpStatusCode.Unauthorized, "admin requires separate credential");
IssuedToken issued;
using (var response = await Send(HttpMethod.Post, "admin/tokens", admin, new IssueTokenRequest("http", 2000000, 90, ["light","pro"])))
{
    response.EnsureSuccessStatusCode(); issued = (await response.Content.ReadFromJsonAsync<IssuedToken>(JsonData.Options))!;
}
Check(await Code(HttpMethod.Get, "admin/tokens", issued.Token) == HttpStatusCode.Unauthorized, "client bearer cannot manage tokens");
var inputRequest = new GatewayRequest("加一只小猫", "light", DesktopState.Initial, new(0,0,1600,1000), "[]", "right/normal", "", DockSettings.AllowedItems);
var client = new GatewayClient(http, endpoint, issued.Token);
var inspected = await client.InspectTokenAsync(default);
Check(inspected.Id == issued.Info.Id && inspected.UsedTokens == 0 && inspected.ReservedTokens == 0,
    "client token verification authenticates without paid model request or quota charge");
await Status(() => new GatewayClient(http, endpoint, "aurora_invalid").InspectTokenAsync(default), "client token verification rejects unauthorized token");
var result = await client.PlanAsync(inputRequest, default);
Check(seenModel == "deepseek-flash" && result.UsedTokens == 30 && result.Plan.Actions[0].Kind == "set_cat_count", "real HTTP light route and metering");
Check(seenSystem.Contains("早上好，指挥官。") && seenSystem.Contains("不要主动推荐、安排或追问新任务"), "light provider receives restrained conversation policy and greeting example");
await client.PlanAsync(inputRequest with { Variant = "pro" }, default);
Check(seenModel == "deepseek-flash", "real HTTP pro uses fixed Flash route");
Check(seenSystem.Contains("早上好，指挥官。") && seenSystem.Contains("用户明确提出操作需求时才规划动作或调用工具"), "pro provider keeps explicit operation support with the same conversation policy");
Check(await Code(HttpMethod.Post, "v1/plan", "wrong", inputRequest) == HttpStatusCode.Unauthorized, "plan requires Aurora token");
var callCount = providerCalls;
Check(await Code(HttpMethod.Post, "v1/plan", issued.Token, inputRequest with { Request = new string('x',4001) }) == HttpStatusCode.OK && callCount + 1 == providerCalls, "long input reaches provider without Aurora character limit");
callCount = providerCalls;
var injected = JsonSerializer.SerializeToNode(inputRequest,JsonData.Options)!.AsObject();
injected["model"]="unapproved-model";
using (var message = new HttpRequestMessage(HttpMethod.Post,"v1/plan"))
{
    message.Headers.Authorization=new("Bearer",issued.Token);
    message.Content=new StringContent(injected.ToJsonString(),Encoding.UTF8,"application/json");
    using var response=await http.SendAsync(message);
    Check(response.StatusCode==HttpStatusCode.BadRequest && providerCalls==callCount,"caller cannot inject provider model or extra contract fields");
}
using (var response = await Send(HttpMethod.Post, "admin/tokens", admin, new IssueTokenRequest("no-budget",1,90,["light"])))
{
    var low = (await response.Content.ReadFromJsonAsync<IssuedToken>(JsonData.Options))!;
    Check(await Code(HttpMethod.Post,"v1/plan",low.Token,inputRequest) == HttpStatusCode.OK && callCount + 1 == providerCalls, "HTTP positive low balance allows paid call");
    Check(await Code(HttpMethod.Post,"v1/plan",low.Token,inputRequest) == HttpStatusCode.PaymentRequired && callCount + 1 == providerCalls, "HTTP exhausted quota prevents next paid call");
    Check(await Code(HttpMethod.Post,"v1/plan",low.Token,inputRequest with {Variant="pro"}) == HttpStatusCode.Forbidden, "HTTP variant restriction");
}
foreach (var failedMode in new[] { "invalid", "shell", "truncated", "bad_usage", "error" })
{
    mode = failedMode;
    using var response = await Send(HttpMethod.Post,"v1/plan",issued.Token,inputRequest);
    var textValue = await response.Content.ReadAsStringAsync();
    Check(response.StatusCode == (failedMode == "truncated" ? HttpStatusCode.RequestEntityTooLarge : HttpStatusCode.BadGateway) && !textValue.Contains(providerSecret) && !textValue.Contains("actions"), "reject unsafe upstream: " + failedMode);
}
mode = "ok";
var chosen = AgentVariant.Light;
var planner = new GatewayPlanner(client, Path.Combine(root,"planner"), () => chosen);
var plan = await planner.PlanAsync("添加小猫", DesktopState.Initial, inputRequest.Screen, default);
var host = new ProbeHost();
var controller = new DesktopController(DesktopState.Initial,inputRequest.Screen,new ProbeStore(),host,new ProbeExternal());
var report = await controller.ExecuteAsync(plan,controller.Snapshot.Revision);
var revision=controller.Snapshot.Revision;
await Status(()=>controller.ExecuteAsync(new("",[new("set_cat_count",Count:2),new("open_website",Url:"https://unapproved.example/")]),revision),"controller still preflights all gateway actions");
Check(controller.Snapshot.Revision==revision && controller.Snapshot.Widgets.Count(widget=>widget.Kind=="cat")==1,"rejected plan performs no partial component mutation");
planner.RecordOutcome("添加小猫", report.Message);
chosen = AgentVariant.Pro;
await planner.PlanAsync("把刚才那只移到右边",controller.Snapshot,inputRequest.Screen,default);
Check(seenModel == "deepseek-flash" && seenConversation.Contains("添加小猫") && seenConversation.Contains("本机执行结果"), "desktop snapshots variant and sends actual execution context");
var restarted = new GatewayPlanner(client,Path.Combine(root,"planner"),()=>chosen);
await restarted.PlanAsync("继续",controller.Snapshot,inputRequest.Screen,default);
Check(seenConversation.Contains("添加小猫"), "gateway context survives restart independently");
var isolated = new GatewayPlanner(client,Path.Combine(root,"other-planner"),()=>chosen);
await isolated.PlanAsync("独立对话验收",DesktopState.Initial,inputRequest.Screen,default);
Check(!seenConversation.Contains("添加小猫"), "planner instances do not share conversation");
mode = "delay";
using (var cancel = new CancellationTokenSource(150))
{
    try { await planner.PlanAsync("取消测试",controller.Snapshot,inputRequest.Screen,cancel.Token); throw new Exception("missing cancel"); }
    catch (OperationCanceledException) { Check(true,"desktop cancellation never returns a plan"); }
}
var serviceLedger = gateway.Services.GetRequiredService<TokenLedger>();
for (var i=0;i<40 && serviceLedger.Inspect(issued.Token).ReservedTokens != 0;i++) await Task.Delay(50);
Check(serviceLedger.Inspect(issued.Token).ReservedTokens == 0, "cancel releases concurrency and conservatively settles quota");
await Status(()=> new GatewayPlanner(client,Path.Combine(root,"timeout"),()=>chosen,timeout:TimeSpan.FromMilliseconds(150))
    .PlanAsync("超时测试",DesktopState.Initial,inputRequest.Screen,default), "desktop deadline enforced");
for (var i=0;i<40 && serviceLedger.Inspect(issued.Token).ReservedTokens != 0;i++) await Task.Delay(50);
mode="ok";
await client.PlanAsync(inputRequest,default);
Check(true,"request succeeds after cancel and timeout");
await Code(HttpMethod.Delete,"admin/tokens/"+issued.Info.Id,admin);
Check(await Code(HttpMethod.Get,"v1/token",issued.Token)==HttpStatusCode.Unauthorized,"HTTP revocation is immediate");
await gateway.StopAsync(); await fake.StopAsync();
using (var noKeyLedger=new TokenLedger(Path.Combine(root,"no-key")))
{
    var unused=noKeyLedger.Issue(new("unused",100000,90,["light"]));
    using var engine=new GatewayEngine(http,new(Path.Combine(root,"no-key"),admin,null,fakeEndpoint),noKeyLedger);
    await Status(()=>engine.PlanAsync(unused.Token,inputRequest,default),"missing provider key fails before spending quota");
    Check(noKeyLedger.Inspect(unused.Token).UsedTokens==0 && noKeyLedger.Inspect(unused.Token).ReservedTokens==0,"unconfigured provider leaves token balance intact");
}
await AdminChecks.Run(root, Check);
await ModelRoutingChecks.Run(root, Check);
await ThinkingEffortChecks.Run(Path.Combine(root, "thinking"), Check);
await CreationGatewayChecks.Run(root, Check);
File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(new { passed=passed.Count,checks=passed,real_deepseek=false },new JsonSerializerOptions { WriteIndented=true }));
Console.WriteLine($"{passed.Count} checks passed; mock provider only.");

sealed class MutableClock : TimeProvider
{ public DateTimeOffset Now = new(2026,10,12,12,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow()=>Now; }
sealed class ProbeHost : IWidgetHost { public void Apply(DesktopState state) { } }
sealed class ProbeStore : IStateStore { public void Save(DesktopState state) { } }
sealed class ProbeExternal : IExternalActions
{ public Task<string> ExecuteAsync(DesktopAction action,DesktopState state,ScreenArea screen,CancellationToken cancellation)=>Task.FromResult("observed"); }
