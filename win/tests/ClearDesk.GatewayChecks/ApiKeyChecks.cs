using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

internal static class ApiKeyChecks
{
    internal static async Task RunAsync(string root, Action<bool, string> check, bool preview = false)
    {
        var directory = Path.Combine(root, "api-key-http"); var clock = new Clock(); var provider = new Provider();
        await using var app = Aurora.Gateway.Program.Build(new(directory, TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/")), upstream:provider, clock:clock);
        app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0");
        var ledger = app.Services.GetRequiredService<TokenLedger>(); var accounts = app.Services.GetRequiredService<AccountStore>();
        var keys = app.Services.GetRequiredService<ApiKeyStore>(); var credentials = app.Services.GetRequiredService<GatewayCredentials>();
        var quota = ledger.Issue(new("key owner", 1_000_000, 90, ["light", "pro"]));
        var owner = accounts.Create(new("preview_user", "PreviewFixture!234", quota.Info.Id));
        var secondQuota = ledger.Issue(new("other owner", 1_000_000, 90, ["light", "pro"]));
        var other = accounts.Create(new("other_user", "OtherFixture!234", secondQuota.Info.Id));
        var identity = accounts.AuthenticateDesktop(new("preview_user", "PreviewFixture!234"), "fixture");
        var otherIdentity = accounts.AuthenticateDesktop(new("other_user", "OtherFixture!234"), "fixture");
        var desktop = accounts.IssueSession(identity); var ownKey = keys.Create(identity, new("桌面工作"));
        await app.StartAsync(); var endpoint = new Uri(app.Urls.Single()); var origin = endpoint.GetLeftPart(UriPartial.Authority);
        using var browser = new HttpClient(new SocketsHttpHandler { UseProxy=false, AllowAutoRedirect=false, CookieContainer=new() }) { BaseAddress=endpoint };
        using var anonymous = new HttpClient(new SocketsHttpHandler { UseProxy=false, AllowAutoRedirect=false, UseCookies=false }) { BaseAddress=endpoint };
        async Task<HttpResponseMessage> Send(HttpClient client, string path, HttpMethod? method = null, object? body = null, string? csrf = null, string? bearer = null, string? requestOrigin = null)
        {
            using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
            if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options:JsonData.Options);
            if (csrf is not null) request.Headers.Add("X-CSRF-Token", csrf);
            if (requestOrigin is not null) request.Headers.Add("Origin", requestOrigin);
            if (bearer is not null) request.Headers.Authorization = new("Bearer", bearer);
            return await client.SendAsync(request);
        }
        async Task<JsonElement> Read(string path)
        { using var response = await Send(browser, path); response.EnsureSuccessStatusCode(); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
        async Task Reject(Action action, string name)
        { await Task.Yield(); try { action(); check(false, name); } catch (Exception e) when (e is GatewayFailure or ArgumentException or IOException or UnauthorizedAccessException) { check(true, name); } }
        async Task Plan(string bearer)
        {
            using var response = await Send(anonymous, "v1/plan", HttpMethod.Post,
                new GatewayRequest("检查认证", "light", DesktopState.Initial, new(0,0,1600,1000), "[]", "", "", []), bearer:bearer);
            response.EnsureSuccessStatusCode();
        }
        await Plan(desktop.AccessToken); await Plan(ownKey.Key);
        if (preview)
        {
            accounts.Register(new("zero_user", "ZeroFixture!234"), "preview");
            File.WriteAllText(Path.Combine(root, "endpoint.txt"), endpoint.AbsoluteUri);
            Console.WriteLine("API key synthetic preview: " + endpoint.GetLeftPart(UriPartial.Authority));
            await app.WaitForShutdownAsync(); return;
        }
        check(ApiKeyProtocol.IsKey(ownKey.Key) && ownKey.Info.ExpiresAt == quota.Info.ExpiresAt, "API key is random and bounded by owner quota expiry");
        check(!File.ReadAllText(Path.Combine(directory,"api-keys.json")).Contains(ownKey.Key), "API key store persists hash only");
        check(ledger.List().Length == 2 && ledger.Inspect(quota.Token).UsedTokens == 34, "account and key requests settle against one quota without creating credit");
        using (var response = await Send(anonymous,"v1/token",bearer:ownKey.Key))
        { var info = await response.Content.ReadFromJsonAsync<TokenInfo>(JsonData.Options); check(response.IsSuccessStatusCode && info?.Id == quota.Info.Id && info.UsedTokens == 34, "API key authenticates directly without browser cookie or account login"); }
        check(accounts.List().Single(a => a.Id == owner.Id).Enabled && provider.Calls == 2, "both authentication modes reach same provider path");
        var history = ledger.Activity();
        check(history.Count(e => e.CredentialKind == "account" && e.ApiKeyId is null) == 1, "account use has trusted login attribution");
        check(history.Count(e => e.CredentialKind == "api_key" && e.ApiKeyId == ownKey.Info.Id && e.ApiKeyName == "桌面工作") == 1, "API key use retains trusted key ID and name");
        using (var response = await Send(anonymous,"client/keys")) check(response.StatusCode == HttpStatusCode.Unauthorized, "anonymous cannot list personal keys");
        using (var response = await Send(anonymous,"admin/overview",bearer:ownKey.Key)) check(response.StatusCode == HttpStatusCode.Unauthorized, "API key grants no administrator access");
        using (var response = await Send(anonymous,"v1/recovery/verify-password",HttpMethod.Post,new RecoveryPasswordRequest("PreviewFixture!234"),bearer:ownKey.Key))
            check(response.StatusCode == HttpStatusCode.Unauthorized, "key cannot bypass account password recovery guarantee");
        using (var response = await Send(browser,"auth/login",HttpMethod.Post,new AccountLoginRequest("preview_user","PreviewFixture!234"),requestOrigin:origin)) response.EnsureSuccessStatusCode();
        var csrf = (await Read("client/session")).GetProperty("csrf").GetString()!;
        var listing = await Read("client/keys");
        check(listing.GetArrayLength() == 1 && !listing.ToString().Contains(ownKey.Key) && !listing.ToString().Contains("hash") && listing[0].GetProperty("last_used_at").ValueKind == JsonValueKind.String, "personal key list is masked with settled last-use date");
        keys.Create(otherIdentity,new("private-other-key"));
        check(!(await Read("client/keys?account_id="+other.Id)).ToString().Contains("private-other-key"), "HTTP query cannot select another account keys");
        using (var response = await Send(browser,"client/keys",HttpMethod.Post,new CreateApiKeyRequest("no origin"),csrf)) check(response.StatusCode == HttpStatusCode.Forbidden, "key creation rejects missing Origin");
        using (var response = await Send(browser,"client/keys",HttpMethod.Post,new CreateApiKeyRequest("cross site"),csrf,requestOrigin:"https://evil.invalid")) check(response.StatusCode == HttpStatusCode.Forbidden, "key creation rejects cross-site Origin");
        using (var response = await Send(browser,"client/keys",HttpMethod.Post,new CreateApiKeyRequest("no csrf"),requestOrigin:origin)) check(response.StatusCode == HttpStatusCode.Forbidden, "key creation rejects missing CSRF");
        using (var response = await Send(browser,"client/keys",HttpMethod.Post,new {name="injected",account_id=other.Id,token_limit=999999},csrf,requestOrigin:origin)) check(response.StatusCode == HttpStatusCode.BadRequest, "key creation rejects injected identity and quota fields");
        using (var response = await Send(browser,"client/keys",HttpMethod.Post,new CreateApiKeyRequest(" "),csrf,requestOrigin:origin)) check(response.StatusCode == HttpStatusCode.BadRequest, "key name is validated before mutation");
        IssuedApiKey created;
        using (var response = await Send(browser,"client/keys",HttpMethod.Post,new CreateApiKeyRequest("第二个 key"),csrf,requestOrigin:origin))
        { response.EnsureSuccessStatusCode(); created = (await response.Content.ReadFromJsonAsync<IssuedApiKey>(JsonData.Options))!; }
        check(ApiKeyProtocol.IsKey(created.Key) && created.Key != ownKey.Key, "personal HTTP creates a unique one-time raw key");
        var restored = new ApiKeyStore(directory, accounts, ledger, clock);
        check(ledger.Inspect(restored.Resolve(created.Key)).Id == quota.Info.Id && !JsonSerializer.Serialize(restored.List(identity)).Contains(created.Key), "hashed key survives independent store restart");
        var local = Path.Combine(root,"api-key-settings"); GatewaySettings.Save(local, GatewaySettings.Create(endpoint.AbsoluteUri,created.Key));
        check(GatewaySettings.Load(local)?.Token == created.Key && !File.ReadAllText(Path.Combine(local,"gateway.json")).Contains(created.Key), "key profile round trips through Windows DPAPI without username");
        using (var response = await Send(browser,"client/keys/"+created.Info.Id,HttpMethod.Delete,requestOrigin:origin)) check(response.StatusCode == HttpStatusCode.Forbidden, "key revoke requires CSRF");
        await Reject(() => keys.Revoke(otherIdentity,created.Info.Id), "other account cannot revoke key by guessed ID");
        var roleKey = keys.Create(otherIdentity,new("role change")); accounts.Update(other.Id,new(Administrator:true));
        await Reject(() => keys.Resolve(roleKey.Key), "account role change invalidates old revision key");
        using (var response = await Send(browser,"client/keys/"+created.Info.Id,HttpMethod.Delete,csrf:csrf,requestOrigin:origin)) check(response.StatusCode == HttpStatusCode.NoContent, "owner can revoke key");
        using (var response = await Send(anonymous,"v1/token",bearer:created.Key)) check(response.StatusCode == HttpStatusCode.Unauthorized, "revoked key immediately fails direct authentication");
        check(ledger.Inspect(quota.Token).UsedTokens == 34 && ledger.Inspect(credentials.Resolve(desktop.AccessToken)).UsedTokens == 34, "key revocation preserves account session and quota usage");
        await AccountProtocol.LogoutAsync(anonymous,endpoint,desktop.AccessToken,default);
        check(ledger.Inspect(keys.Resolve(ownKey.Key)).UsedTokens == 34, "desktop account logout does not require or revoke independent key");
        accounts.Update(owner.Id,new(Password:"UpdatedFixture!234"));
        await Reject(() => keys.Resolve(ownKey.Key), "password reset invalidates old account revision keys");
        identity = accounts.AuthenticateDesktop(new("preview_user","UpdatedFixture!234"),"fixture");
        var later = keys.Create(identity,new("new revision")); accounts.Update(owner.Id,new(Enabled:false));
        await Reject(() => keys.Resolve(later.Key), "disabled owner cannot use key");
        accounts.Update(owner.Id,new(Enabled:true)); identity = accounts.AuthenticateDesktop(new("preview_user","UpdatedFixture!234"),"fixture");
        var expiring = keys.Create(identity,new("expiry")); clock.Now += TimeSpan.FromDays(91);
        await Reject(() => keys.Resolve(expiring.Key), "expired owner quota or key blocks access"); clock.Now -= TimeSpan.FromDays(91);
        var revokedQuotaKey = keys.Create(identity,new("quota revocation")); ledger.Revoke(quota.Info.Id);
        await Reject(() => keys.Resolve(revokedQuotaKey.Key), "revoked owner quota blocks key without resetting history");
        var zero = accounts.Register(new("zero_user","ZeroFixture!234"),"zero"); var zeroKey = keys.Create(zero,new("zero"));
        check(ledger.Inspect(keys.Resolve(zeroKey.Key)).TokenLimit == 0, "zero-credit user can create and authenticate key");
        await Reject(() => ledger.Reserve(keys.Resolve(zeroKey.Key),"light",1), "zero-credit key cannot reserve paid request");
        for (var i=0;i<19;i++) keys.Create(zero,new("key-"+i));
        await Reject(() => keys.Create(zero,new("over limit")), "per-account key creation is bounded");
        keys.Revoke(zero,zeroKey.Info.Id); var replacement = keys.Create(zero,new("replacement"));
        check(keys.List(zero).Length == 20 && ApiKeyProtocol.IsKey(replacement.Key), "revoked key frees a slot while settled history stays separate");
        var failingDir = Path.Combine(root,"key-write-failure"); Directory.CreateDirectory(failingDir);
        var failing = new ApiKeyStore(failingDir,accounts,ledger,clock); Directory.CreateDirectory(Path.Combine(failingDir,"api-keys.json"));
        await Reject(() => failing.Create(zero,new("write fail")), "failed atomic key write cannot publish key");
        check(failing.List(zero).Length == 0 && Directory.GetFiles(failingDir,"*.tmp").Length == 0, "failed key save keeps previous memory and cleans temp file");
        var corrupt = Path.Combine(root,"key-corrupt"); Directory.CreateDirectory(corrupt); File.WriteAllText(Path.Combine(corrupt,"api-keys.json"),"{invalid");
        try { _=new ApiKeyStore(corrupt,accounts,ledger,clock); check(false,"corrupt key file"); } catch (JsonException) { check(File.ReadAllText(Path.Combine(corrupt,"api-keys.json")) == "{invalid", "corrupt key file is preserved and refuses reset"); }
        await app.StopAsync();
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now {get;set;}=DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class Provider : HttpMessageHandler
    {
        public int Calls {get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return Task.FromResult(ModelMetadataFixture.Reply());
            Calls++;
            var body = JsonSerializer.Serialize(new {choices=new[] {new {finish_reason="stop",message=new {content="{\"reply\":\"ok\",\"actions\":[]}"}}},usage=new {prompt_tokens=10,completion_tokens=7,total_tokens=17}});
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {Content=new StringContent(body,Encoding.UTF8,"application/json")});
        }
    }
}
