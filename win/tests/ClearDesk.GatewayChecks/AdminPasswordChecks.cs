using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

static class AdminPasswordChecks
{
    public static async Task RunAsync(string root, Action<bool,string> check)
    {
        var directory=Path.Combine(root,"admin-password"); var clock=new Clock();var secret=TokenLedger.Secret();
        await using var app=Aurora.Gateway.Program.Build(new(directory,secret,null,new Uri("https://provider.invalid/")),clock:clock);
        app.Urls.Clear();app.Urls.Add("http://127.0.0.1:0");await app.StartAsync();var endpoint=new Uri(app.Urls.Single());var origin=endpoint.GetLeftPart(UriPartial.Authority);
        var store=app.Services.GetRequiredService<AccountStore>();var ledger=app.Services.GetRequiredService<TokenLedger>();
        var quota=ledger.Issue(new("roles",100000,1,["light","pro"]));var user=store.Create(new("desktop_user","DesktopFixture!234",quota.Info.Id));
        using var http=new HttpClient(new SocketsHttpHandler{UseCookies=true,AllowAutoRedirect=false}){BaseAddress=endpoint};
        async Task<HttpResponseMessage> Send(string path,HttpMethod? method=null,object? body=null,string? csrf=null,string? requestOrigin=null,string? bearer=null)
        {
            using var request=new HttpRequestMessage(method??HttpMethod.Get,path);
            if(body is not null)request.Content=JsonContent.Create(body,body.GetType(),options:JsonData.Options);
            if(csrf is not null)request.Headers.Add("X-Aurora-CSRF",csrf);
            if(requestOrigin is not null)request.Headers.Add("Origin",requestOrigin);
            if(bearer is not null)request.Headers.Authorization=new("Bearer",bearer);
            return await http.SendAsync(request);
        }
        async Task<string> Login(string username,string password)
        {
            using var r=await Send("admin/login",HttpMethod.Post,new AccountLoginRequest(username,password),requestOrigin:origin);
            r.EnsureSuccessStatusCode();var result=await r.Content.ReadFromJsonAsync<JsonElement>();
            check(result.GetProperty("username").GetString()==username&&!result.GetProperty("setup").GetBoolean(),"password login identifies verified administrator "+username);
            return result.GetProperty("csrf").GetString()!;
        }
        using(var r=await Send("admin/setup",HttpMethod.Post,new AccountLoginRequest("attacker","InvalidFixture!234"),requestOrigin:origin))check(r.StatusCode==HttpStatusCode.Unauthorized&&!store.HasAdministrator,"public page cannot create a first administrator without SSH setup authorization");
        using(var r=await Send("admin/setup-status"))check(r.StatusCode==HttpStatusCode.Unauthorized,"first setup status requires trusted local maintenance credential");
        var first=store.CreateFirstAdministrator(new("owner_fixture","OwnerFixture!234"));
        check(store.List().Single(a=>a.Id==first.Id) is {Administrator:true,TokenId:null},"first administrator has no fabricated quota or legacy token");
        try{store.CreateFirstAdministrator(new("second_fixture","OtherFixture!234"));check(false,"duplicate bootstrap");}catch(GatewayFailure e){check(e.Status==409,"first administrator creation is single-use and atomic");}
        using(var r=await Send("admin/login",HttpMethod.Post,new AccountLoginRequest("owner_fixture","WrongFixture!234"),requestOrigin:origin))check(r.StatusCode==HttpStatusCode.Unauthorized,"incorrect website password is rejected");
        using(var r=await Send("admin/login",HttpMethod.Post,new AccountLoginRequest("desktop_user","DesktopFixture!234"),requestOrigin:origin))check(r.StatusCode==HttpStatusCode.Unauthorized,"correct desktop password grants no website administrator permission");
        using(var r=await Send("admin/login",HttpMethod.Post,new AccountLoginRequest("owner_fixture","OwnerFixture!234"),requestOrigin:"https://evil.invalid"))check(r.StatusCode==HttpStatusCode.Forbidden,"website password login enforces same-origin before hashing credentials");
        using(var r=await Send("admin/login",HttpMethod.Post,new AccountLoginRequest("owner_fixture","OwnerFixture!234")))check(r.StatusCode==HttpStatusCode.Forbidden,"website login rejects missing browser Origin");
        using(var r=await Send("admin/login",HttpMethod.Post,new {ticket="legacy"},requestOrigin:origin))check(r.StatusCode==HttpStatusCode.BadRequest,"old SSH ticket cannot be used as ordinary website login");
        var csrf=await Login("owner_fixture","OwnerFixture!234");
        using(var r=await Send("admin/overview"))check(r.IsSuccessStatusCode,"password-authenticated cookie accesses actual admin overview");
        using(var r=await Send("admin/accounts/"+first.Id,HttpMethod.Put,new AccountUpdate(TokenId:new string('0',32)),csrf,origin))check(r.StatusCode==HttpStatusCode.BadRequest,"unavailable quota is an input error rather than a false admin authentication failure");
        var attached=ledger.Issue(new("first administrator desktop",100000,90,["light","pro"]));ledger.Settle(ledger.Reserve(attached.Token,"light",20),9);
        using(var r=await Send("admin/accounts/"+first.Id,HttpMethod.Put,new AccountUpdate(TokenId:attached.Info.Id),csrf,origin))check(r.IsSuccessStatusCode,"first administrator can explicitly attach an existing desktop quota");
        var desktop=await AccountProtocol.LoginAsync(http,endpoint,new("owner_fixture","OwnerFixture!234"),default);
        check(desktop.Quota.Id==attached.Info.Id&&desktop.Quota.UsedTokens==9,"one username and password authenticates both entrances with original quota usage");
        using(var r=await Send("admin/accounts/"+first.Id,HttpMethod.Put,new AccountUpdate(TokenId:quota.Info.Id),csrf,origin))check(r.StatusCode==HttpStatusCode.Conflict&&store.List().Single(a=>a.Id==first.Id).TokenId==attached.Info.Id,"existing binding cannot be replaced to reset or borrow quota");
        using(var r=await Send("admin/accounts/"+first.Id,HttpMethod.Put,new AccountUpdate(Enabled:false),csrf,origin))check(r.StatusCode==HttpStatusCode.Conflict&&store.IsAdministrator(first),"last enabled administrator cannot be disabled");
        using(var r=await Send("admin/accounts/"+first.Id,HttpMethod.Put,new AccountUpdate(Administrator:false),csrf,origin))check(r.StatusCode==HttpStatusCode.Conflict,"last enabled administrator cannot lose its role");
        var second=store.Create(new("second_admin","SecondFixture!234",Administrator:true));
        store.Update(first.Id,new(Password:"RevisedFixture!234"));
        using(var r=await Send("admin/overview"))check(r.StatusCode==HttpStatusCode.Unauthorized,"password reset immediately invalidates already-issued website cookie");
        using(var r=await Send("admin/login",HttpMethod.Post,new AccountLoginRequest("owner_fixture","OwnerFixture!234"),requestOrigin:origin))check(r.StatusCode==HttpStatusCode.Unauthorized,"old website password fails after reset");
        csrf=await Login("owner_fixture","RevisedFixture!234");store.Update(first.Id,new(Enabled:false));
        using(var r=await Send("admin/overview"))check(r.StatusCode==HttpStatusCode.Unauthorized,"account disable immediately invalidates website cookie");
        store.Update(first.Id,new(Enabled:true));
        csrf=await Login("second_admin","SecondFixture!234");
        using(var r=await Send("admin/accounts/"+user.Id,HttpMethod.Put,new AccountUpdate(Administrator:true),csrf,origin))check(r.IsSuccessStatusCode,"authorized admin can explicitly grant website role through CSRF-protected command");
        await Login("desktop_user","DesktopFixture!234");store.Update(user.Id,new(Administrator:false));
        using(var r=await Send("admin/overview"))check(r.StatusCode==HttpStatusCode.Unauthorized,"role removal invalidates cookie despite unchanged password");
        clock.Now+=TimeSpan.FromMinutes(6);ledger.Revoke(quota.Info.Id);
        store.Update(user.Id,new(Administrator:true));await Login("desktop_user","DesktopFixture!234");
        using(var r=await Send("admin/overview"))check(r.IsSuccessStatusCode,"administrator access is independent of revoked desktop quota");
        var restored=new AccountStore(directory,ledger,clock);check(restored.AuthenticateAdministrator(new("owner_fixture","RevisedFixture!234"),"restart").Id==first.Id,"administrator password and role survive account-store restart");
        var newAccess=new AdminAccess(secret,restored,clock);var fakeContext=new Microsoft.AspNetCore.Http.DefaultHttpContext();fakeContext.Request.Path="/admin/overview";fakeContext.Request.Host=new("127.0.0.1");fakeContext.Connection.RemoteIpAddress=IPAddress.Loopback;
        fakeContext.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>(new LimitFeature());
        try{await newAccess.Authorize(fakeContext,_=>Task.CompletedTask);check(false,"restart cookie");}catch(GatewayFailure){check(true,"new admin session owner does not inherit cookies after restart");}
        var oldDirectory=Path.Combine(root,"legacy-account-roles");Directory.CreateDirectory(oldDirectory);
        var document=JsonNode.Parse(File.ReadAllText(Path.Combine(directory,"accounts.json")))!;
        var kept=document["accounts"]!.AsArray().Single(a=>a!["username"]!.GetValue<string>()=="desktop_user")!.DeepClone();kept.AsObject().Remove("administrator");kept.AsObject().Remove("revision");
        File.WriteAllText(Path.Combine(oldDirectory,"accounts.json"),new JsonObject{["version"]=1,["accounts"]=new JsonArray(kept)}.ToJsonString());
        var legacy=new AccountStore(oldDirectory,ledger,clock);check(!legacy.List().Single().Administrator,"pre-role account format loads as non-administrator without implicit permission elevation");
        check(!File.ReadAllText(Path.Combine(directory,"accounts.json")).Contains("RevisedFixture!234")&&!File.ReadAllText(Path.Combine(directory,"accounts.json")).Contains("SecondFixture!234"),"website and client share hashed password storage without plaintext admin credential");
        await app.StopAsync();
    }
    private sealed class Clock:TimeProvider{internal DateTimeOffset Now=DateTimeOffset.UtcNow;public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class LimitFeature:Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature{public bool IsReadOnly=>false;public long? MaxRequestBodySize{get;set;}}
}
