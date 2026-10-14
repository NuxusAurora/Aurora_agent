using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class AccountChecks
{
    internal static async Task RunAsync(string root, Action<bool, string> check)
    {
        var clock = new Clock(); var directory = Path.Combine(root, "account-http");
        var provider = new Provider();
        await using var app = Aurora.Gateway.Program.Build(new(directory, TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/")), upstream: provider, clock: clock);
        app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new(app.Urls.Single()) };
        var ledger = app.Services.GetRequiredService<TokenLedger>(); var accounts = app.Services.GetRequiredService<AccountStore>();
        var quota = ledger.Issue(new("account quota", 1_000_000, 90, ["light", "pro"]));
        ledger.Settle(ledger.Reserve(quota.Token, "light", 100), 23);
        const string password = "AccountFixture!234";
        var account = accounts.Create(new(" JACKY ", password, quota.Info.Id));
        check(account.Username == "jacky" && accounts.List().Length == 1, "account username normalized and bound to existing quota");
        async Task Reject(Action action, string label)
        {
            await Task.Yield(); try { action(); check(false, label); }
            catch (Exception error) when (error is GatewayFailure or ArgumentException or InvalidDataException) { check(true, label); }
        }
        await Reject(() => accounts.Create(new("Jacky", password, quota.Info.Id)), "duplicate username/quota binding rejected");
        await Reject(() => accounts.Create(new("other", "short", quota.Info.Id)), "weak account password rejected before commit");
        await Reject(() => accounts.Create(new("bad username", password, quota.Info.Id)), "invalid username rejected");
        check(!File.ReadAllText(Path.Combine(directory, "accounts.json")).Contains(password), "server stores password hash rather than plaintext");
        var wrong = await http.PostAsJsonAsync("v1/login", new AccountLoginRequest("jacky", "WrongFixture!234"), JsonData.Options);
        var unknown = await http.PostAsJsonAsync("v1/login", new AccountLoginRequest("unknown", "WrongFixture!234"), JsonData.Options);
        check(wrong.StatusCode == HttpStatusCode.Unauthorized && unknown.StatusCode == wrong.StatusCode && await wrong.Content.ReadAsStringAsync() == await unknown.Content.ReadAsStringAsync(), "wrong and unknown account credentials have identical public errors");
        var login = await AccountProtocol.LoginAsync(http, http.BaseAddress!, new("JACKY", password), default);
        check(AccountProtocol.IsSession(login.AccessToken) && login.Username == "jacky" && login.Quota.UsedTokens == 23, "actual HTTP password login returns random credential with existing usage");
        check(!File.ReadAllText(Path.Combine(directory, "accounts.json")).Contains(login.AccessToken), "persistent sessions contain credential hashes only");
        using var auth = new HttpRequestMessage(HttpMethod.Get, "v1/token"); auth.Headers.Authorization = new("Bearer", login.AccessToken);
        using var infoResponse = await http.SendAsync(auth);
        var info = await infoResponse.Content.ReadFromJsonAsync<TokenInfo>(JsonData.Options);
        check(infoResponse.IsSuccessStatusCode && info?.Id == quota.Info.Id && info.UsedTokens == 23, "account session authorizes the same quota identity without exposing raw legacy token");
        var restored = new AccountStore(directory, ledger, clock);
        check(ledger.Inspect(restored.Resolve(login.AccessToken)).Id == quota.Info.Id, "hashed login session survives server account-store restart");
        accounts.Update(account.Id, new(Enabled: true));
        check(ledger.Inspect(accounts.Resolve(login.AccessToken)).Id == quota.Info.Id, "idempotent enable preserves current device sessions");
        var reservation = ledger.Reserve(restored.Resolve(login.AccessToken), "pro", 100); ledger.Settle(reservation, 17);
        check(ledger.Inspect(quota.Token).UsedTokens == 40, "account requests share quota and billing with existing record");
        var origin = new HttpRequestMessage(HttpMethod.Post, "v1/login") { Content = JsonContent.Create(new AccountLoginRequest("jacky", password), options: JsonData.Options) };
        origin.Headers.Add("Origin", "https://evil.invalid");
        check((await http.SendAsync(origin)).StatusCode == HttpStatusCode.Forbidden, "cross-site password login rejected before credentials");
        var rebound = new HttpRequestMessage(HttpMethod.Post, "v1/login") { Content = JsonContent.Create(new AccountLoginRequest("jacky", password), options: JsonData.Options) }; rebound.Headers.Host = "evil.invalid";
        check((await http.SendAsync(rebound)).StatusCode == HttpStatusCode.Forbidden, "DNS-rebinding host cannot use local plaintext login");
        using var oversized = new StringContent("{\"username\":\"jacky\",\"password\":\"" + new string('x', 5000) + "\"}", System.Text.Encoding.UTF8, "application/json");
        var beforeOversize = File.ReadAllBytes(Path.Combine(directory, "accounts.json"));
        var oversizedResponse = await http.PostAsync("v1/login", oversized);
        check(oversizedResponse.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge &&
            beforeOversize.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, "accounts.json"))), "password endpoint rejects oversized body before account mutation; HTTP " + (int)oversizedResponse.StatusCode);
        var wrongFields = new StringContent("{\"username\":\"jacky\",\"password\":\"AccountFixture!234\",\"admin\":true}", System.Text.Encoding.UTF8, "application/json");
        check((await http.PostAsync("v1/login", wrongFields)).StatusCode == HttpStatusCode.BadRequest, "caller cannot add privilege fields to account login");
        await AccountProtocol.LogoutAsync(http, http.BaseAddress!, login.AccessToken, default);
        await Reject(() => accounts.Resolve(login.AccessToken), "logout immediately revokes current credential");
        check(ledger.Inspect(quota.Token).UsedTokens == 40, "logout never resets usage or revokes independent legacy token");
        login = accounts.Login(new("jacky", password), "reset-fixture");
        using (var model = new HttpRequestMessage(HttpMethod.Post, "v1/plan")
        {
            Content = JsonContent.Create(new GatewayRequest("仅验证账号连接", "light", DesktopState.Initial, new(0, 0, 1600, 1000), "[]", "", "", []), options: JsonData.Options)
        })
        {
            model.Headers.Authorization = new("Bearer", login.AccessToken); using var response = await http.SendAsync(model);
            check(response.IsSuccessStatusCode && ledger.Inspect(quota.Token).UsedTokens == 70 && !provider.Body.Contains(password) && !provider.Body.Contains(login.AccessToken),
                "account session reaches model planner and bills quota without forwarding login secrets");
        }
        accounts.Update(account.Id, new(Password: "UpdatedFixture!234"));
        await Reject(() => accounts.Resolve(login.AccessToken), "password reset revokes all previous account sessions");
        await Reject(() => accounts.Login(new("jacky", password), "reset-fixture"), "previous password rejected after reset");
        login = accounts.Login(new("jacky", "UpdatedFixture!234"), "reset-fixture");
        accounts.Update(account.Id, new(Enabled: false));
        await Reject(() => accounts.Resolve(login.AccessToken), "account disable immediately revokes sessions");
        await Reject(() => accounts.Login(new("jacky", "UpdatedFixture!234"), "reset-fixture"), "disabled account cannot log in");
        accounts.Update(account.Id, new(Enabled: true));
        var initial = accounts.Login(new("jacky", "UpdatedFixture!234"), "session-cap");
        for (var index = 0; index < 5; index++) accounts.Login(new("jacky", "UpdatedFixture!234"), "session-cap");
        await Reject(() => accounts.Resolve(initial.AccessToken), "sixth device login evicts oldest credential without unlimited sessions");
        for (var index = 0; index < 5; index++)
            await Reject(() => accounts.Login(new("jacky", "WrongFixture!234"), "lock-fixture"), "account lock attempt " + (index + 1));
        try { accounts.Login(new("jacky", "UpdatedFixture!234"), "lock-fixture"); check(false, "locked password"); }
        catch (GatewayFailure error) { check(error.Status == 429, "five failed passwords temporarily lock the known account"); }
        var lockedRestart = new AccountStore(directory, ledger, clock);
        try { lockedRestart.Login(new("jacky", "UpdatedFixture!234"), "new-source"); check(false, "restart lock"); }
        catch (GatewayFailure error) { check(error.Status == 429, "account lock survives service restart"); }
        clock.Now += TimeSpan.FromMinutes(6);
        login = accounts.Login(new("jacky", "UpdatedFixture!234"), "new-source");
        check(AccountProtocol.IsSession(login.AccessToken), "temporary account lock expires by injected clock");
        for (var index = 0; index < 20; index++)
            try { accounts.Login(new("unknown", "WrongFixture!234"), "rate-fixture"); } catch (GatewayFailure) { }
        try { accounts.Login(new("unknown", "WrongFixture!234"), "rate-fixture"); check(false, "login rate"); }
        catch (GatewayFailure error) { check(error.Status == 429, "real-source limiter covers unknown usernames as well as existing users"); }
        clock.Now += TimeSpan.FromDays(31);
        await Reject(() => accounts.Resolve(login.AccessToken), "persisted credential expires without accepting old session");
        check(!login.ToString().Contains(login.AccessToken) && !new AccountLoginRequest("jacky", password).ToString().Contains(password), "diagnostic record strings redact passwords and access credentials");
        var malformed = Path.Combine(root, "bad-accounts"); Directory.CreateDirectory(malformed); File.WriteAllText(Path.Combine(malformed, "accounts.json"), "{invalid}");
        try { _ = new AccountStore(malformed, ledger); check(false, "corrupt accounts"); }
        catch (JsonException) { check(File.ReadAllText(Path.Combine(malformed, "accounts.json")) == "{invalid}", "corrupt account store fails closed and retains original"); }
        await app.StopAsync();
    }
    private sealed class Clock : TimeProvider { internal DateTimeOffset Now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Provider : HttpMessageHandler
    {
        internal string Body = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            Body = await request.Content!.ReadAsStringAsync(cancellation);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = "stop", message = new { content = JsonSerializer.Serialize(new ActionPlan("账号连接已验证", []), JsonData.Options) } } }, usage = new { prompt_tokens = 20, completion_tokens = 10, total_tokens = 30 } }) };
        }
    }
}
