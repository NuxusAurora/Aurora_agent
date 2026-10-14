using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

static class AdminChecks
{
    public static async Task Run(string root, Action<bool,string> check)
    {
        var directory = Path.Combine(root,"admin");
        var clock = new AdminClock(); var admin = TokenLedger.Secret(); var key = TokenLedger.Secret();
        var options = new GatewayOptions(directory,admin,null,new Uri("https://api.deepseek.com/"));
        string seenKey="",seenModel="";
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var delay = false;
        using var handler = new MockHandler(async message =>
        {
            seenKey=message.Headers.Authorization!.Parameter!;
            using var body=JsonDocument.Parse(await message.Content!.ReadAsStringAsync());
            seenModel=body.RootElement.GetProperty("model").GetString()!;
            if(delay){started.TrySetResult();await release.Task;}
            return new(HttpStatusCode.OK){Content=JsonContent.Create(new {
                choices=new[]{new {finish_reason="stop",message=new {content=JsonSerializer.Serialize(new ActionPlan("连接成功",[]),JsonData.Options)}}},
                usage=new {prompt_tokens=20,completion_tokens=10,total_tokens=30}})};
        });
        await using var app = Aurora.Gateway.Program.Build(options,upstream:handler,clock:clock);
        app.Urls.Clear();app.Urls.Add("http://127.0.0.1:0");await app.StartAsync();
        var endpoint=new Uri(app.Urls.Single());
        using var http=new HttpClient(new SocketsHttpHandler {UseCookies=true,AllowAutoRedirect=false}){BaseAddress=endpoint};
        async Task<HttpResponseMessage> Send(string path,HttpMethod? method=null,object? body=null,string? bearer=null,string? csrf=null,string? origin=null)
        {
            using var message=new HttpRequestMessage(method??HttpMethod.Get,path);
            if(bearer is not null)message.Headers.Authorization=new("Bearer",bearer);
            if(csrf is not null)message.Headers.Add("X-Aurora-CSRF",csrf);
            if(origin is not null)message.Headers.Add("Origin",origin);
            if(body is not null)message.Content=JsonContent.Create(body,body.GetType(),options:JsonData.Options);
            return await http.SendAsync(message);
        }
        async Task<string> Ticket()
        {using var r=await Send("admin/login-ticket",HttpMethod.Post,bearer:admin);r.EnsureSuccessStatusCode();return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString()!;}
        var origin=endpoint.GetLeftPart(UriPartial.Authority);
        using(var r=await Send("admin/"))check(r.IsSuccessStatusCode&&(await r.Content.ReadAsStringAsync()).Contains("Aurora 管理")&&r.Headers.Contains("Content-Security-Policy"),"embedded admin page has strict CSP");
        using(var r=await Send("admin/overview"))check(r.StatusCode==HttpStatusCode.Unauthorized,"dashboard data requires admin session");
        using(var m=new HttpRequestMessage(HttpMethod.Get,"admin/overview"))
        {m.Headers.Host="evil.example";m.Headers.Authorization=new("Bearer",admin);using var r=await http.SendAsync(m);check(r.StatusCode==HttpStatusCode.Unauthorized,"DNS rebinding host cannot access admin");}
        var external=new DefaultHttpContext();external.Request.Path="/admin/overview";external.Request.Host=new("127.0.0.1:5284");external.Request.Headers.Authorization="Bearer "+admin;external.Connection.RemoteIpAddress=IPAddress.Parse("203.0.113.10");
        try{await new AdminAccess(admin,app.Services.GetRequiredService<AccountStore>()).Authorize(external,_=>Task.CompletedTask);throw new Exception("external admin accepted");}catch(GatewayFailure e){check(e.Status==401,"admin rejects non-loopback peer even with key");}
        var expired=await Ticket();clock.Now+=TimeSpan.FromSeconds(31);using(var r=await Send("admin/bootstrap",HttpMethod.Post,new BootstrapRequest(expired),origin:origin))check(r.StatusCode==HttpStatusCode.Unauthorized,"first setup ticket expires after 30 seconds");
        var ticket=await Ticket();
        using(var r=await Send("admin/bootstrap",HttpMethod.Post,new BootstrapRequest(ticket),origin:"https://evil.example"))check(r.StatusCode==HttpStatusCode.Forbidden,"cross-site first setup rejected without consuming ticket");
        string csrf;
        using(var r=await Send("admin/bootstrap",HttpMethod.Post,new BootstrapRequest(ticket),origin:origin))
        {r.EnsureSuccessStatusCode();csrf=(await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("csrf").GetString()!;var cookie=r.Headers.GetValues("Set-Cookie").Single();check(cookie.Contains("httponly",StringComparison.OrdinalIgnoreCase)&&cookie.Contains("samesite=strict",StringComparison.OrdinalIgnoreCase)&&cookie.Contains("path=/admin"),"browser session cookie is HttpOnly and SameSite Strict");}
        using(var r=await Send("admin/bootstrap",HttpMethod.Post,new BootstrapRequest(ticket),origin:origin))check(r.StatusCode==HttpStatusCode.Unauthorized,"first setup ticket cannot be reused");
        using(var r=await Send("admin/overview"))check(r.StatusCode==HttpStatusCode.Unauthorized,"first setup cookie cannot read administrative data");
        var administrator = new AccountLoginRequest("admin_fixture", "AdministratorFixture!234");
        using(var r=await Send("admin/setup",HttpMethod.Post,administrator,origin:origin))check(r.StatusCode==HttpStatusCode.Forbidden,"first administrator setup requires CSRF");
        using(var r=await Send("admin/setup",HttpMethod.Post,administrator,csrf:csrf,origin:origin))
        {r.EnsureSuccessStatusCode();var value=await r.Content.ReadFromJsonAsync<JsonElement>();csrf=value.GetProperty("csrf").GetString()!;check(!value.GetProperty("setup").GetBoolean()&&value.GetProperty("username").GetString()==administrator.Username,"protected first setup creates administrator and rotates into password identity session");}
        using(var r=await Send("admin/login-ticket",HttpMethod.Post,bearer:admin))check(r.StatusCode==HttpStatusCode.Conflict,"initialized website cannot receive an automatic SSH login ticket");
        using(var r=await Send("admin/session"))check(r.IsSuccessStatusCode&&(await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("csrf").GetString()==csrf,"cookie authenticates session without admin key in browser");
        var accountQuota = app.Services.GetRequiredService<TokenLedger>().Issue(new("account admin fixture", 1000000, 90, ["light","pro"]));
        var accountCreate = new CreateAccountRequest("browser_fixture", "BrowserFixture!234", accountQuota.Info.Id);
        using(var r=await Send("admin/accounts",HttpMethod.Post,accountCreate,origin:origin)) check(r.StatusCode==HttpStatusCode.Forbidden,"account creation requires CSRF even in valid admin session");
        string accountId;
        using(var r=await Send("admin/accounts",HttpMethod.Post,accountCreate,csrf:csrf,origin:origin))
        { r.EnsureSuccessStatusCode(); var body=await r.Content.ReadAsStringAsync(); accountId=JsonSerializer.Deserialize<AccountInfo>(body,JsonData.Options)!.Id; check(!body.Contains(accountCreate.Password),"admin account creation never echoes password"); }
        using(var r=await Send("admin/accounts")) { var body=await r.Content.ReadAsStringAsync(); check(r.IsSuccessStatusCode&&body.Contains("browser_fixture")&&!body.Contains("password_hash")&&!body.Contains("sessions"),"admin list exposes account metadata without password/session hashes"); }
        var accountLogin=app.Services.GetRequiredService<AccountStore>().Login(new(accountCreate.Username,accountCreate.Password),"admin-fixture");
        using(var plain=new HttpClient(new SocketsHttpHandler{UseCookies=false}){BaseAddress=endpoint})
        using(var accountRequest=new HttpRequestMessage(HttpMethod.Get,"admin/accounts"))
        { accountRequest.Headers.Authorization=new("Bearer",accountLogin.AccessToken); using var r=await plain.SendAsync(accountRequest); check(r.StatusCode==HttpStatusCode.Unauthorized,"desktop account credential grants no administrative access"); }
        using(var r=await Send("admin/accounts/"+accountId,HttpMethod.Put,new AccountUpdate(Enabled:false),csrf:csrf,origin:origin)) check(r.IsSuccessStatusCode,"authorized admin can disable account through HTTP");
        try { app.Services.GetRequiredService<AccountStore>().Resolve(accountLogin.AccessToken); check(false,"disabled browser account"); }
        catch(GatewayFailure) { check(true,"HTTP account disable invalidates already-issued desktop credential"); }
        var update=new ProviderUpdate(key,"deepseek-flash","deepseek-v4-pro");
        using(var r=await Send("admin/provider",HttpMethod.Put,update,origin:origin))check(r.StatusCode==HttpStatusCode.Forbidden,"cookie write without CSRF rejected");
        using(var r=await Send("admin/provider",HttpMethod.Put,update,csrf:csrf,origin:"https://evil.example"))check(r.StatusCode==HttpStatusCode.Forbidden,"cross-site authenticated configuration rejected");
        using(var r=await Send("admin/provider",HttpMethod.Put,update,csrf:csrf,origin:origin))check(r.IsSuccessStatusCode&&!(await r.Content.ReadAsStringAsync()).Contains(key),"provider write persists without echoing key");
        check(new ProviderSettings(options).Snapshot().Key==key,"web provider credential survives restart");
        using(var r=await Send("admin/provider",HttpMethod.Put,update with {Key="invalid key"},csrf:csrf,origin:origin))check(r.StatusCode==HttpStatusCode.BadRequest&&new ProviderSettings(options).Snapshot().Key==key,"invalid settings preserve existing credential");
        var ledger=app.Services.GetRequiredService<TokenLedger>();var token=ledger.Issue(new("web-test",1000000,90,["light","pro"]));
        var engine=app.Services.GetRequiredService<GatewayEngine>();var request=new GatewayRequest("仅回答成功","light",DesktopState.Initial,new(0,0,1600,1000),"[]","","",[]);
        delay=true;var inFlight=engine.PlanAsync(token.Token,request,default);await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var replacement=TokenLedger.Secret();
        using(var r=await Send("admin/provider",HttpMethod.Put,new ProviderUpdate(replacement,"replacement-light","replacement-pro"),csrf:csrf,origin:origin))r.EnsureSuccessStatusCode();
        check(seenKey==key&&seenModel=="deepseek-flash","in-flight request retains original credential and model snapshot");
        delay=false;release.TrySetResult();await inFlight;await engine.PlanAsync(token.Token,request with {Variant="pro"},default);
        check(seenKey==replacement&&seenModel=="replacement-pro","next request uses the new credential and selected model");
        var entries=ledger.Activity();check(entries.Length==2&&entries.All(e=>e.InputTokens==20&&e.OutputTokens==10&&e.ChargedTokens==30&&!e.Estimated)&&entries.Any(e=>e.Variant=="pro"),"activity records provider usage and model with atomic quota settlement");
        using(var r=await Send("admin/overview")){var text=await r.Content.ReadAsStringAsync();check(r.IsSuccessStatusCode&&!text.Contains(replacement)&&!text.Contains(key)&&!text.Contains(token.Token)&&!text.Contains(admin)&&text.Contains("charged_tokens"),"overview exposes usage without any raw credentials");}
        using(var r=await Send("admin/provider",HttpMethod.Put,new ProviderUpdate(null,"replacement-light","replacement-pro",true),csrf:csrf,origin:origin))r.EnsureSuccessStatusCode();
        check(new ProviderSettings(options with {DeepSeekKey=key}).Snapshot().Key is null,"explicit clear remains cleared despite legacy environment seed");
        var before=ledger.Inspect(token.Token).UsedTokens;try{await engine.PlanAsync(token.Token,request,default);throw new Exception("clear failed");}catch(GatewayFailure e){check(e.Code=="provider_not_configured"&&ledger.Inspect(token.Token).UsedTokens==before,"cleared provider rejects request before spending quota");}
        using(var r=await Send("admin/logout",HttpMethod.Post,csrf:csrf,origin:origin))r.EnsureSuccessStatusCode();
        using(var r=await Send("admin/overview"))check(r.StatusCode==HttpStatusCode.Unauthorized,"logout removes server session");
        using(var r=await Send("admin/login",HttpMethod.Post,administrator,origin:origin))r.EnsureSuccessStatusCode();clock.Now+=TimeSpan.FromHours(9);
        using(var r=await Send("admin/overview"))check(r.StatusCode==HttpStatusCode.Unauthorized,"browser session expires without refresh extension");
        await app.StopAsync();
        var ledgerDirectory=Path.Combine(root,"history-bound");IssuedToken old;
        using(var bounded=new TokenLedger(ledgerDirectory,clock)){old=bounded.Issue(new("legacy",100000,365,["light"]));}
        var path=Path.Combine(ledgerDirectory,"tokens.json");var legacy=JsonNode.Parse(File.ReadAllText(path))!;legacy[0]!.AsObject().Remove("usage");File.WriteAllText(path,legacy.ToJsonString());
        using(var bounded=new TokenLedger(ledgerDirectory,clock))
        {
            check(bounded.Inspect(old.Token).UsedTokens==0,"legacy token ledger opens without history field");
            for(var i=0;i<510;i++){clock.Now+=TimeSpan.FromMinutes(1);bounded.Settle(bounded.Reserve(old.Token,"light",100),i==0?null:3,new("light","mock","success",2,1));}
            check(bounded.Activity().Length==500&&bounded.Inspect(old.Token).UsedTokens==1627,"bounded activity retains aggregate accounting after older records expire");
            clock.Now+=TimeSpan.FromSeconds(1);
            bounded.Settle(bounded.Reserve(old.Token,"light",100),null,new("light","mock","cancelled",null,null));
            check(bounded.Activity()[0].Estimated&&bounded.Activity()[0].ChargedTokens==100,"uncertain cancellation is visibly conservative rather than confirmed usage");
        }
        using(var restored=new TokenLedger(ledgerDirectory,clock))check(restored.Activity().Length==500&&restored.Inspect(old.Token).UsedTokens==1727,"activity and quota both survive restart");
    }
    private sealed class AdminClock : TimeProvider
    {public DateTimeOffset Now=DateTimeOffset.UtcNow;public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class MockHandler(Func<HttpRequestMessage,Task<HttpResponseMessage>> send) : HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>
        ModelMetadataFixture.IsRequest(request) ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { data = new[] { "deepseek-flash", "deepseek-v4-pro", "replacement-light", "replacement-pro" }.Select(id => new { id, context_window = 1048576, max_output_tokens = 16384 }) }) }) : send(request);}
}
