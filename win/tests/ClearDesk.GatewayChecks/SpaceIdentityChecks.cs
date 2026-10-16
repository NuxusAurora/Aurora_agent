using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

internal static class SpaceIdentityChecks
{
    public static async Task HttpAsync(string root, Action<bool,string> check)
    {
        var previous=Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE");
        var priorKey=Environment.GetEnvironmentVariable("AURORA_PORTAL_BRIDGE_KEY");
        Environment.SetEnvironmentVariable("AURORA_UNIFIED_SPACE","true");
        Environment.SetEnvironmentVariable("AURORA_PORTAL_BRIDGE_KEY",new('s',43));
        try
        {
            using var handler=new Authority();
            await using var app=Aurora.Gateway.Program.Build(new(Path.Combine(root,"http"),TokenLedger.Secret(),null,new("https://provider.invalid/")),
                spaceAuthority:new(new HttpClient(handler),new('s',43)));
            app.Urls.Clear();app.Urls.Add("http://127.0.0.1:0");await app.StartAsync();
            using var http=new HttpClient(new SocketsHttpHandler {AllowAutoRedirect=false,UseProxy=false,UseCookies=false}) {BaseAddress=new(app.Urls.Single())};
            http.DefaultRequestHeaders.Add("X-Aurora-Portal-Bridge",new string('s',43));
            async Task<JsonElement> Post(string path,object value)
            {
                using var response=await http.PostAsync(path,JsonContent.Create(value,options:JsonData.Options));
                if(!response.IsSuccessStatusCode)throw new Exception(path+" "+await response.Content.ReadAsStringAsync());
                return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
            }
            var subject=Guid.NewGuid().ToString("D");var browserSession=TokenLedger.Secret();
            var status=await Post("internal/portal-sso/status",new PortalSubject(subject,browserSession));
            check(status.GetProperty("bound").GetBoolean(),"HTTP verified space subject auto-provisions without binding");
            using(var old=await http.PostAsJsonAsync("v1/login",new {username="old",password="OldPassword123"}))check((int)old.StatusCode==410,"HTTP legacy password login disabled");
            foreach(var route in new[] {"auth/login","auth/register","auth/desktop/login","auth/desktop/register","admin/accounts","admin/setup","admin/bootstrap"})
            {
                using var oldRoute=await http.PostAsJsonAsync(route,new {username="old",password="OldPassword123"});
                check((int)oldRoute.StatusCode==410,"HTTP independent account entry disabled: "+route);
            }
            var verifier=BrowserLoginProtocol.Secret();
            var start=await Post("v1/browser-login/start",new BrowserLoginStart("http://127.0.0.1:45873/aurora/callback/",BrowserLoginProtocol.Secret(),BrowserLoginProtocol.Challenge(verifier)));
            var request=start.GetProperty("request_id").GetString()!;
            var ticket=await Post("internal/portal-sso/ticket",new PortalTicket(subject,browserSession,"client",request));
            using var consume=await http.PostAsync("internal/portal-sso/consume",JsonContent.Create(new PortalConsume(subject,browserSession,ticket.GetProperty("code").GetString()!),options:JsonData.Options));
            consume.EnsureSuccessStatusCode();http.DefaultRequestHeaders.Add("Cookie",consume.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
            var profile=await http.GetFromJsonAsync<JsonElement>("client/session");
            check(profile.GetProperty("account_id").GetString()==status.GetProperty("account_id").GetString(),"HTTP client cookie uses immutable space subject identity");
            http.DefaultRequestHeaders.Add("Origin",http.BaseAddress!.GetLeftPart(UriPartial.Authority));
            http.DefaultRequestHeaders.Add("X-CSRF-Token",profile.GetProperty("csrf").GetString());
            var authorization=await Post("client/desktop",new ClientDesktopRequest(request));
            var query=Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(authorization.GetProperty("redirect_uri").GetString()!).Query);
            var exchange=await Post("v1/browser-login/exchange",new BrowserLoginExchange(request,query["code"]!,verifier));
            var bearer=exchange.GetProperty("access_token").GetString()!;
            check(exchange.GetProperty("username").GetString()==handler.Name,"HTTP space SSO completes desktop PKCE exchange");
            using (var anonymous = await http.GetAsync("v1/client-identity"))
                check(anonymous.StatusCode == HttpStatusCode.Unauthorized, "version identity rejects browser cookies and bridge-only requests");
            using (var identityRequest = new HttpRequestMessage(HttpMethod.Get, "v1/client-identity"))
            {
                identityRequest.Headers.Authorization = new("Bearer", bearer);
                using var identityResponse = await http.SendAsync(identityRequest);
                var identityValue = await identityResponse.Content.ReadFromJsonAsync<JsonElement>();
                check(identityResponse.IsSuccessStatusCode && identityValue.GetProperty("subject").GetString() == subject,
                    "version identity is derived from authenticated desktop session, never client subject");
            }
            using var verification=new HttpRequestMessage(HttpMethod.Post,"v1/recovery/verify-password") {Content=JsonContent.Create(new RecoveryPasswordRequest("Eight888"),options:JsonData.Options)};
            var projected = app.Services.GetRequiredService<AccountStore>().EnsureSpace(subject);
            var owner = new DesktopAccountIdentity(projected.Id, projected.Revision);
            var apiKeys = app.Services.GetRequiredService<ApiKeyStore>();
            var key = apiKeys.Create(owner, new("version fixture"));
            using (var keyRequest = new HttpRequestMessage(HttpMethod.Get, "v1/client-identity"))
            {
                keyRequest.Headers.Authorization = new("Bearer", key.Key);
                using var keyResponse = await http.SendAsync(keyRequest);
                check(keyResponse.IsSuccessStatusCode && (await keyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("subject").GetString() == subject,
                    "API key version identity uses its live owning space account");
            }
            verification.Headers.Authorization=new("Bearer",bearer);
            using var verified=await http.SendAsync(verification);check(verified.StatusCode==HttpStatusCode.NoContent,"HTTP recovery adapter validates space password");
            handler.Version=new('c',64);
            using (var expiredIdentity = new HttpRequestMessage(HttpMethod.Get, "v1/client-identity"))
            {
                expiredIdentity.Headers.Authorization = new("Bearer", bearer);
                using var deniedIdentity = await http.SendAsync(expiredIdentity);
                check(deniedIdentity.StatusCode == HttpStatusCode.Unauthorized, "version confirmation rejects a desktop session after password change");
            }
            using var tokenRequest=new HttpRequestMessage(HttpMethod.Get,"v1/token");tokenRequest.Headers.Authorization=new("Bearer",bearer);
            using var revoked=await http.SendAsync(tokenRequest);check(revoked.StatusCode==HttpStatusCode.Unauthorized,"HTTP space password reset revokes old desktop token");
            handler.Admin=true;
            await Post("internal/portal-sso/status",new PortalSubject(subject,browserSession));
            var adminTicket=await Post("internal/portal-sso/ticket",new PortalTicket(subject,browserSession,"admin"));
            using var adminConsume=await http.PostAsync("internal/portal-sso/consume",JsonContent.Create(new PortalConsume(subject,browserSession,adminTicket.GetProperty("code").GetString()!),options:JsonData.Options));
            adminConsume.EnsureSuccessStatusCode();http.DefaultRequestHeaders.Remove("Cookie");
            http.DefaultRequestHeaders.Add("Cookie",adminConsume.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
            var adminProfile=await http.GetFromJsonAsync<JsonElement>("admin/session");
            check(adminProfile.GetProperty("unified_space").GetBoolean(),"HTTP space owner receives unified administrator session");
            var html=await http.GetStringAsync("admin");
            check(html.Contains("aurora-space-only") && html.Contains("id=\"new-account\" hidden"),"administrator UI hides independent account creation and redirects expired login to space");
        }
        finally {Environment.SetEnvironmentVariable("AURORA_UNIFIED_SPACE",previous);Environment.SetEnvironmentVariable("AURORA_PORTAL_BRIDGE_KEY",priorKey);}
    }
    private sealed class RecoveryHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    }
    private sealed class Authority : HttpMessageHandler
    {
        public string Version = new('a', 64);
        public bool Admin, Missing, Offline;
        public string Name = "空间内测";
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline) throw new HttpRequestException();
            var body = JsonDocument.Parse(request.Content!.ReadAsStream()).RootElement;
            var password = body.GetProperty("password");
            if (request.Headers.GetValues("X-Aurora-Portal-Bridge").Single() != new string('s',43) || Missing ||
                password.ValueKind != JsonValueKind.Null && password.GetString() != "Eight888") return new(HttpStatusCode.Unauthorized);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { subject=body.GetProperty("subject").GetString(), version=Version, username=Name, administrator=Admin }) };
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(Send(request,cancellationToken));
    }
    public static void Run(string root, Action<bool,string> check)
    {
        Directory.CreateDirectory(root);
        using var ledger = new TokenLedger(root);
        using var handler = new Authority(); using var http = new HttpClient(handler);
        var authority = new SpaceIdentityAuthority(http,new('s',43));
        var accounts = new AccountStore(root,ledger,space:authority);
        var subject = Guid.NewGuid().ToString("D");
        void Denied(Action action,string label) { try { action(); check(false,label); } catch (GatewayFailure) { check(true,label); } }
        var identity = accounts.EnsureSpace(subject);
        check(identity.Username == "空间内测" && !identity.Id.Contains('-'),"space nickname and stable subject projection");
        check(accounts.EnsureSpace(subject) == identity && ledger.List().Length == 1,"repeat login creates one zero quota only");
        var desktop = new DesktopAccountIdentity(identity.Id, identity.Revision);
        check(accounts.Profile(desktop).Quota.TokenLimit == 0,"new space member receives no implicit quota");
        var session = accounts.IssueSession(desktop);
        var restarted = new AccountStore(root, ledger, space: authority);
        check(ledger.Inspect(restarted.Resolve(session.AccessToken)).Id == session.Quota.Id,
            "existing desktop session survives gateway restart without login");
        accounts.VerifyRecoveryPassword(session.AccessToken,"Eight888","fixture");
        check(true,"recovery verifies the actual eight-character space password online");
        using (var recoveryHttp = new HttpClient(new RecoveryHandler()))
            RecoveryPasswordProtocol.VerifyAsync(recoveryHttp,new Uri("https://nuxusaurora.cn/"),session.AccessToken,"Eight888",CancellationToken.None).GetAwaiter().GetResult();
        check(true,"desktop recovery protocol accepts the space eight-character minimum");
        Denied(()=>accounts.VerifyRecoveryPassword(session.AccessToken,"wrongpass","fixture"),"wrong space password rejected");
        Denied(()=>accounts.Login(new(identity.Id,"LegacyPassword123"),"fixture"),"space identity cannot log in through independent password store");
        Denied(()=>accounts.Update(identity.Id,new(Password:"AnotherPassword123!")),"gateway cannot change space password");
        handler.Version=new('b',64);
        Denied(()=>accounts.Resolve(session.AccessToken),"space password change revokes desktop credential immediately");
        var revised=accounts.EnsureSpace(subject);
        check(revised.Revision>identity.Revision && ledger.List().Length==1,"space reauthentication preserves quota without duplicate identity");
        handler.Admin=true;
        revised=accounts.EnsureSpace(subject);
        check(accounts.IsAdministrator(revised),"administrator comes from space authority");
        handler.Admin=false;
        Denied(()=>accounts.IsAdministrator(revised),"space role removal rejects stale admin session");
        revised=accounts.EnsureSpace(subject);
        check(!accounts.IsAdministrator(revised),"member remains nonadministrator");
        handler.Missing=true;
        Denied(()=>accounts.EnsureSpace(subject),"deleted or unverified space identity rejected");
        handler.Missing=false;handler.Offline=true;
        Denied(()=>accounts.Profile(new(revised.Id,revised.Revision)),"authority outage fails closed");
        handler.Offline=false;
        var restored=new AccountStore(root,ledger,space:authority);
        check(restored.EnsureSpace(subject)==revised,"space projection survives gateway restart");
        var legacyQuota=ledger.Issue(new("old internal fixture",1000,30,["light","pro"]));
        restored.Create(new("old_fixture","OldFixturePassword123",legacyQuota.Info.Id));
        var legacySession=restored.Login(new("old_fixture","OldFixturePassword123"),"fixture");
        var previous=Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE");
        Environment.SetEnvironmentVariable("AURORA_UNIFIED_SPACE","true");
        try
        {
            Denied(()=>restored.Resolve(legacySession.AccessToken),"unified policy rejects old account sessions even before data cleanup");
            var sso=new PortalSso(root,new('s',43),restored);
            var status=JsonSerializer.SerializeToElement(sso.Status(new(subject,new('x',43))));
            check(status.GetProperty("bound").GetBoolean() && status.GetProperty("account_id").GetString()==identity.Id,"SSO works without legacy binding");
            Denied(()=>sso.Bind(new(subject,new('x',43),"old_user","OldPassword123!")),"legacy binding disabled in unified policy");
            var ticket=JsonSerializer.SerializeToElement(sso.Issue(new(subject,new('x',43),"client")));
            var context=new DefaultHttpContext();
            var consumed=JsonSerializer.SerializeToElement(sso.Consume(context,new(subject,new('x',43),ticket.GetProperty("code").GetString()!),new ClientAccess(restored),new AdminAccess("fixture-admin-secret",restored)));
            check(consumed.GetProperty("redirect").GetString()=="/client/" && context.Response.Headers.SetCookie.Count==1,"space SSO signs directly into client");
            Denied(()=>sso.Consume(context,new(subject,new('x',43),ticket.GetProperty("code").GetString()!),new ClientAccess(restored),new AdminAccess("fixture-admin-secret",restored)),"space SSO code remains single-use");
        }
        finally { Environment.SetEnvironmentVariable("AURORA_UNIFIED_SPACE",previous); }
    }
}
