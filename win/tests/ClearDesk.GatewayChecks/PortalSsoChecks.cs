using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ClearDesk.GatewayProtocol;

internal static class PortalSsoChecks
{
    internal static async Task HttpAsync(string root, Action<bool,string> check)
    {
        var previous = Environment.GetEnvironmentVariable("AURORA_PORTAL_BRIDGE_KEY");
        var secret = TokenLedger.Secret();
        Environment.SetEnvironmentVariable("AURORA_PORTAL_BRIDGE_KEY",secret);
        try
        {
            await using var app = Aurora.Gateway.Program.Build(new(Path.Combine(root,"http"),TokenLedger.Secret(),null,new("https://provider.invalid/")));
            app.Urls.Clear();app.Urls.Add("http://127.0.0.1:0");await app.StartAsync();
            using var http = new HttpClient(new SocketsHttpHandler {AllowAutoRedirect=false,UseProxy=false,UseCookies=false}) {BaseAddress=new(app.Urls.Single())};
            var accounts=app.Services.GetRequiredService<AccountStore>();
            var quota=app.Services.GetRequiredService<TokenLedger>().Issue(new("portal http",10000,30,["light","pro"]));
            accounts.Create(new("portal_http","PortalHttpFixture!234",quota.Info.Id));
            var subject=Guid.NewGuid().ToString("D");var session=TokenLedger.Secret();
            async Task<JsonElement> Post(string path,object value)
            {
                using var response=await http.PostAsync(path,JsonContent.Create(value,options:JsonData.Options));
                response.EnsureSuccessStatusCode();return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
            }
            using(var denied=await http.PostAsJsonAsync("internal/portal-sso/bind",new {invalid=true}))
                check(denied.StatusCode==HttpStatusCode.Forbidden,"HTTP bridge authenticates before JSON binding");
            http.DefaultRequestHeaders.Add("X-Aurora-Portal-Bridge",secret);
            using(var large=new HttpRequestMessage(HttpMethod.Post,"internal/portal-sso/status") {Content=new StringContent(new string('x',9000))})
            {
                large.Headers.ConnectionClose=true;
                using var oversized=await http.SendAsync(large);
                check(!oversized.IsSuccessStatusCode,"HTTP bridge bounds body before parsing");
            }
            await Post("internal/portal-sso/bind",new PortalBind(subject,session,"portal_http","PortalHttpFixture!234"));
            var verifier=BrowserLoginProtocol.Secret();
            var start=await Post("v1/browser-login/start",new BrowserLoginStart("http://127.0.0.1:45873/aurora/callback/",BrowserLoginProtocol.Secret(),BrowserLoginProtocol.Challenge(verifier)));
            var request=start.GetProperty("request_id").GetString()!;
            var ticket=await Post("internal/portal-sso/ticket",new PortalTicket(subject,session,"client",request));
            using var consume=await http.PostAsync("internal/portal-sso/consume",JsonContent.Create(new PortalConsume(subject,session,ticket.GetProperty("code").GetString()!),options:JsonData.Options));
            consume.EnsureSuccessStatusCode();
            var destination=JsonSerializer.Deserialize<JsonElement>(await consume.Content.ReadAsStringAsync()).GetProperty("redirect").GetString();
            check(destination=="/client/?request="+request,"HTTP SSO preserves desktop intent");
            var cookie=consume.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
            http.DefaultRequestHeaders.Add("Cookie",cookie);
            var profile=await http.GetFromJsonAsync<JsonElement>("client/session");
            check(profile.GetProperty("username").GetString()=="portal_http","HTTP SSO signs into original client identity");
            http.DefaultRequestHeaders.Add("Origin",http.BaseAddress!.GetLeftPart(UriPartial.Authority));
            http.DefaultRequestHeaders.Add("X-CSRF-Token",profile.GetProperty("csrf").GetString());
            var authorization=await Post("client/desktop",new ClientDesktopRequest(request));
            var callback=new Uri(authorization.GetProperty("redirect_uri").GetString()!);
            var query=Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(callback.Query);
            var exchange=await Post("v1/browser-login/exchange",new BrowserLoginExchange(request,query["code"]!,verifier));
            check(exchange.GetProperty("username").GetString()=="portal_http","SSO desktop consent and PKCE exchange retain original account");
        }
        finally {Environment.SetEnvironmentVariable("AURORA_PORTAL_BRIDGE_KEY",previous);}
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
    internal static void Run(string root, Action<bool,string> check)
    {
        Directory.CreateDirectory(root); var clock = new Clock(); var key = TokenLedger.Secret();
        var ledger = new TokenLedger(root, clock); var accounts = new AccountStore(root, ledger, clock);
        var quota = ledger.Issue(new("sso quota", 10000, 30, ["light","pro"]));
        var account = accounts.Create(new("sso_user", "SsoFixturePassword!234", quota.Info.Id));
        accounts.Create(new("sso_admin", "SsoFixturePassword!234", Administrator:true));
        var sso = new PortalSso(root, key, accounts, clock);
        var subject = Guid.NewGuid().ToString("D"); var other = Guid.NewGuid().ToString("D"); var session = TokenLedger.Secret();
        var access = new ClientAccess(accounts, clock); var admin = new AdminAccess(TokenLedger.Secret(), accounts, clock);
        JsonElement Json(object value) => JsonSerializer.SerializeToElement(value, JsonData.Options);
        void Reject(Action action, string label) { try { action(); } catch (Exception e) when (e is GatewayFailure or ArgumentException) { check(true,label); return; } throw new Exception(label); }
        DefaultHttpContext Context() { var c = new DefaultHttpContext(); c.Connection.RemoteIpAddress=IPAddress.Loopback; c.Request.Headers["X-Aurora-Portal-Bridge"]=key; return c; }
        var context = Context(); sso.RequireBridge(context); check(true,"loopback bridge accepted");
        context.Connection.RemoteIpAddress=IPAddress.Parse("203.0.113.1");Reject(()=>sso.RequireBridge(context),"remote bridge rejected with correct key");
        context=Context();context.Request.Headers["X-Aurora-Portal-Bridge"]="wrong";Reject(()=>sso.RequireBridge(context),"wrong bridge key rejected");
        Reject(()=>new PortalSso(root,"",accounts).RequireBridge(Context()),"missing key fails closed");
        check(!Json(sso.Status(new(subject,session))).GetProperty("bound").GetBoolean(),"unbound subject has no privileges");
        sso.Bind(new(subject,session,"sso_user","SsoFixturePassword!234"));
        var state=Json(sso.Status(new(subject,session)));check(state.GetProperty("bound").GetBoolean()&&!state.GetProperty("administrator").GetBoolean(),"normal role preserved");
        check(!File.ReadAllText(Path.Combine(root,"portal-bindings.json")).Contains("SsoFixturePassword"),"bindings contain no password");
        Reject(()=>sso.Bind(new(other,session,"sso_user","SsoFixturePassword!234")),"duplicate Aurora binding rejected");
        Reject(()=>sso.Bind(new(subject,session,"sso_admin","SsoFixturePassword!234")),"website account cannot switch binding");
        Reject(()=>sso.Issue(new(subject,session,"admin")),"normal account denied administrator ticket");
        Reject(()=>sso.Issue(new(subject,session,"https://evil.invalid")),"arbitrary redirect rejected");
        Reject(()=>sso.Issue(new(subject,session,"client","invalid")),"invalid desktop request rejected");
        var code=Json(sso.Issue(new(subject,session,"client"))).GetProperty("code").GetString()!;
        Reject(()=>sso.Consume(Context(),new(other,session,code),access,admin),"ticket bound to subject");
        Reject(()=>sso.Consume(Context(),new(subject,TokenLedger.Secret(),code),access,admin),"ticket bound to website session");
        context=Context();var result=Json(sso.Consume(context,new(subject,session,code),access,admin));
        check(result.GetProperty("redirect").GetString()=="/client/"&&context.Response.Headers.SetCookie.Any(c=>c!.Contains("aurora_client=")&&c.Contains("secure")&&c.Contains("httponly")),"secure HttpOnly client cookie issued");
        Reject(()=>sso.Consume(Context(),new(subject,session,code),access,admin),"ticket single-use");
        code=Json(sso.Issue(new(subject,session,"client"))).GetProperty("code").GetString()!;clock.Now+=TimeSpan.FromSeconds(31);
        Reject(()=>sso.Consume(Context(),new(subject,session,code),access,admin),"expired ticket rejected");
        var adminSubject=Guid.NewGuid().ToString("D");sso.Bind(new(adminSubject,session,"sso_admin","SsoFixturePassword!234"));
        check(Json(sso.Status(new(adminSubject,session))).GetProperty("administrator").GetBoolean(),"actual administrator recognized");
        code=Json(sso.Issue(new(adminSubject,session,"admin"))).GetProperty("code").GetString()!;
        check(Json(sso.Consume(Context(),new(adminSubject,session,code),access,admin)).GetProperty("redirect").GetString()=="/admin/", "admin destination fixed");
        check(Json(new PortalSso(root,key,accounts,clock).Status(new(subject,session))).GetProperty("bound").GetBoolean(),"binding persists");
        accounts.Update(account.Id,new(Password:"ChangedFixturePassword!234"));
        check(!Json(sso.Status(new(subject,session))).GetProperty("bound").GetBoolean(),"password change invalidates binding");
        check(ledger.List().Single().UsedTokens==0,"SSO preserves quota");
    }
}
