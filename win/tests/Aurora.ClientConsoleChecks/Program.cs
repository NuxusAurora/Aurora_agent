using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

var root = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(Path.GetTempPath(), "aurora-console-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var clock = new ConsoleClock();
await using var app = Aurora.Gateway.Program.Build(new(root, TokenLedger.Secret(), null, new("https://provider.invalid/")), clock:clock);
app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:" + (args.Length > 2 && int.TryParse(args[2], out var previewPort) && previewPort is > 1024 and <= 65535 ? previewPort : 0));
if (args.Length > 0 && args[0] == "--serve")
{
    await app.StartAsync(); File.WriteAllText(Path.Combine(root, "endpoint.txt"), app.Urls.Single());
    Console.WriteLine("Existing synthetic console preview: " + app.Urls.Single()); await app.WaitForShutdownAsync(); return;
}
var ledger = app.Services.GetRequiredService<TokenLedger>(); var accounts = app.Services.GetRequiredService<AccountStore>();
var first = ledger.Issue(new("console one", 1_000_000, 90, ["light", "pro"]));
var second = ledger.Issue(new("console two", 1_000_000, 90, ["light", "pro"]));
var owner = accounts.Create(new("preview_user", "PreviewFixture!234", first.Info.Id));
accounts.Create(new("other_user", "OtherFixture!234", second.Info.Id));
var other = ledger.Reserve(second.Token, "pro", 100); ledger.Settle(other, 99, new("pro", "other-private-model", "success", 55, 44));
if (args.Length > 0 && args[0] == "--preview")
{
    accounts.Register(new("zero_user", "ZeroFixture!234"), "preview");
    for (var i = 28; i >= 0; i--)
    {
        clock.Now = DateTimeOffset.UtcNow.AddDays(-i);
        var variant = i % 3 == 0 ? "pro" : "light";
        var amount = 1200 + (i % 7) * 700;
        var reservation = ledger.Reserve(first.Token, variant, amount);
        ledger.Settle(reservation, i == 4 ? null : amount - 80, new(variant, variant == "pro" ? "fixture-beta" : "fixture-alpha", i == 4 ? "timeout" : "success", i == 4 ? null : amount - 280, i == 4 ? null : 200));
        if (i % 4 == 0)
        {
            var extraVariant = variant == "pro" ? "light" : "pro";
            var extra = ledger.Reserve(first.Token, extraVariant, 400);
            ledger.Settle(extra, 380, new(extraVariant, extraVariant == "pro" ? "fixture-beta" : "fixture-alpha", "success", 300, 80));
        }
    }
    clock.Now = DateTimeOffset.UtcNow;
    string verifier = BrowserLoginProtocol.Secret(), state = BrowserLoginProtocol.Secret(), requestId = "";
    app.MapGet("/test/connection", (BrowserLoginStore store) =>
    {
        var endpoint = new Uri(app.Urls.Single());
        var start = store.Start(new(new Uri(endpoint, "/aurora/callback/").AbsoluteUri, state, BrowserLoginProtocol.Challenge(verifier)), "preview");
        requestId = start.RequestId; return Results.Redirect(BrowserLoginProtocol.ClientPageUri(endpoint, requestId).AbsoluteUri);
    });
    app.MapGet("/aurora/callback/", (HttpContext context, BrowserLoginStore store) =>
    {
        if (context.Request.Query["state"] != state) return Results.BadRequest();
        var reply = store.Exchange(new(requestId, context.Request.Query["code"].ToString(), verifier));
        File.WriteAllText(Path.Combine(root, "browser-result.json"), JsonSerializer.Serialize(new {reply.Username, returned=true}));
        return Results.Content("Aurora synthetic callback completed", "text/plain");
    });
    await app.StartAsync(); File.WriteAllText(Path.Combine(root, "endpoint.txt"), app.Urls.Single());
    Console.WriteLine("Synthetic console preview: " + app.Urls.Single());
    await app.WaitForShutdownAsync(); return;
}
var one = ledger.Reserve(first.Token, "light", 100); ledger.Settle(one, 37, new("light", "fixture", "success", 20, 17));
var unknown = ledger.Reserve(first.Token, "pro", 100); ledger.Settle(unknown, null, new("pro", "fixture", "timeout", null, null));
await app.StartAsync(); var endpoint = new Uri(app.Urls.Single()); var origin = endpoint.GetLeftPart(UriPartial.Authority);
var passed = new List<string>();
void Check(bool condition, string name) { if (!condition) throw new Exception(name); passed.Add(name); }
HttpClient Browser() => new(new SocketsHttpHandler { UseProxy=false, AllowAutoRedirect=false, CookieContainer=new CookieContainer() }) { BaseAddress=endpoint };
using var browser = Browser(); using var otherBrowser = Browser();
async Task Login(HttpClient client, string username, string password)
{
    using var request = new HttpRequestMessage(HttpMethod.Post, "auth/login") { Content=JsonContent.Create(new AccountLoginRequest(username, password), options:JsonData.Options) };
    request.Headers.Add("Origin", origin); using var response = await client.SendAsync(request); response.EnsureSuccessStatusCode();
}
async Task<JsonElement> Usage(HttpClient client, string path = "client/usage")
{ using var response = await client.GetAsync(path); response.EnsureSuccessStatusCode(); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
using (var response = await browser.GetAsync("client/usage")) Check(response.StatusCode == HttpStatusCode.Unauthorized, "anonymous usage denied");
await Login(browser, "preview_user", "PreviewFixture!234"); await Login(otherBrowser, "other_user", "OtherFixture!234");
var usage = await Usage(browser); var rows = usage.GetProperty("events").EnumerateArray().ToArray();
Check(rows.Length == 2 && rows.Sum(r => r.GetProperty("charged_tokens").GetInt64()) == 137, "own settled and estimated charges returned");
Check(rows.Any(r => r.GetProperty("estimated").GetBoolean() && r.GetProperty("input_tokens").ValueKind == JsonValueKind.Null), "unknown provider usage remains unknown");
Check(usage.GetProperty("retained_limit").GetInt32() == 500 && usage.GetProperty("as_of").GetDateTimeOffset() == clock.Now, "bounded history and server time declared");
Check(!usage.ToString().Contains(second.Info.Id) && !usage.ToString().Contains("other-private-model"), "other account history never disclosed");
Check(!usage.ToString().Contains("token_id") && !usage.ToString().Contains(first.Token) && !usage.ToString().Contains("password") && !usage.ToString().Contains("csrf"), "usage omits quota identity and credentials");
var otherUsage = await Usage(otherBrowser);
Check(otherUsage.GetProperty("events").GetArrayLength() == 1 && otherUsage.GetProperty("events")[0].GetProperty("charged_tokens").GetInt64() == 99, "second browser stays isolated");
Check((await Usage(browser, "client/usage?token_id=" + second.Info.Id)).ToString() == usage.ToString(), "HTTP query cannot select another quota");
using (var response = await browser.GetAsync("admin/overview")) Check(response.StatusCode == HttpStatusCode.Unauthorized, "personal cookie grants no administrator permission");
using (var response = await browser.PostAsJsonAsync("client/usage", new {token_id=second.Info.Id})) Check(response.StatusCode == HttpStatusCode.Forbidden, "usage keeps cross-site write guard");
using (var request = new HttpRequestMessage(HttpMethod.Post, "client/usage") {Content=JsonContent.Create(new {token_id=second.Info.Id})})
{
    request.Headers.Add("Origin", origin); using var response = await browser.SendAsync(request);
    Check(response.StatusCode == HttpStatusCode.MethodNotAllowed, "usage query has no mutation endpoint");
}
foreach (var path in new[] {"client/", "auth/client.css", "auth/client.js", "auth/charts.mjs", "auth/stars.js", "auth/style.css", "auth/login"})
{
    using var response = await browser.GetAsync(path); Check(response.IsSuccessStatusCode, "resource served: " + path);
    Check(response.Headers.CacheControl?.NoStore == true, "no-store: " + path);
}
using (var response = await browser.GetAsync("client/"))
{
    var html = await response.Content.ReadAsStringAsync();
    Check(new[] {"page-usage", "page-keys", "page-recharge", "page-bills", "支付未接入"}.All(html.Contains), "four console sections and truthful unavailable states");
    Check(!html.Contains("请求明细") && !html.Contains("usage-rows"), "request detail table removed");
    Check(html.Contains("group-model") && html.Contains("group-key") && html.Contains("type=\"module\""), "model and API key switch loads isolated chart module");
    Check(response.Headers.GetValues("Content-Security-Policy").Single().Contains("script-src 'self'"), "console keeps strict same-origin CSP");
}
var before = ledger.Inspect(first.Token).UsedTokens;
for (var i = 0; i < 3; i++) _ = await Usage(browser);
Check(ledger.Inspect(first.Token).UsedTokens == before, "usage reads never charge or change quota");
for (var i = 0; i < 501; i++) { clock.Now += TimeSpan.FromSeconds(3); var r = ledger.Reserve(first.Token, "light", 1); ledger.Settle(r, 1, new("light", "fixture", "success", 1, 0)); }
usage = await Usage(browser);
Check(usage.GetProperty("events").GetArrayLength() == 500 && ledger.Inspect(first.Token).UsedTokens == before + 501, "history truncation preserves cumulative usage");
var timestamps = usage.GetProperty("events").EnumerateArray().Select(r => r.GetProperty("at").GetDateTimeOffset()).ToArray();
Check(timestamps.SequenceEqual(timestamps.OrderDescending()), "history is newest first");
accounts.Update(owner.Id, new(Password:"UpdatedFixture!234"));
using (var response = await browser.GetAsync("client/usage")) Check(response.StatusCode == HttpStatusCode.Unauthorized, "password reset invalidates usage session");
await Login(browser, "preview_user", "UpdatedFixture!234"); accounts.Update(owner.Id, new(Enabled:false));
using (var response = await browser.GetAsync("client/usage")) Check(response.StatusCode == HttpStatusCode.Unauthorized, "disabled account cannot read usage");
accounts.Update(owner.Id, new(Enabled:true)); await Login(browser, "preview_user", "UpdatedFixture!234"); clock.Now += TimeSpan.FromHours(9);
using (var response = await browser.GetAsync("client/usage")) Check(response.StatusCode == HttpStatusCode.Unauthorized, "expired browser session cannot read usage");
await Login(browser, "preview_user", "UpdatedFixture!234"); ledger.Revoke(first.Info.Id);
using (var response = await browser.GetAsync("client/usage")) Check(response.StatusCode == HttpStatusCode.Unauthorized, "revoked quota cannot read usage");
File.WriteAllText(Path.Combine(root, "results.json"), JsonSerializer.Serialize(new {passed=passed.Count, checks=passed}));
Console.WriteLine($"PASS {passed.Count} client console checks");

sealed class ConsoleClock : TimeProvider
{
    public DateTimeOffset Now {get;set;} = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}
