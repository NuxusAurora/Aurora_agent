using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

internal static class RegistrationChecks
{
    internal static async Task RunAsync(string root, Action<bool, string> check)
    {
        var directory = Path.Combine(root, "registration"); var secret = TokenLedger.Secret(); var clock = new Clock();
        await using var app = Aurora.Gateway.Program.Build(new(directory, secret, null, new("https://provider.invalid/")), clock: clock);
        app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
        var endpoint = new Uri(app.Urls.Single()); var origin = endpoint.GetLeftPart(UriPartial.Authority);
        var accounts = app.Services.GetRequiredService<AccountStore>(); var ledger = app.Services.GetRequiredService<TokenLedger>();
        var cookies = new CookieContainer();
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, CookieContainer = cookies }) { BaseAddress = endpoint };
        async Task<HttpResponseMessage> Send(string path, HttpMethod? method = null, object? body = null, string? requestOrigin = null, string? csrf = null, string? bearer = null)
        {
            using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
            if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: JsonData.Options);
            if (requestOrigin is not null) request.Headers.Add("Origin", requestOrigin);
            if (csrf is not null) request.Headers.Add("X-CSRF-Token", csrf);
            if (bearer is not null) request.Headers.Authorization = new("Bearer", bearer);
            return await http.SendAsync(request);
        }
        async Task<JsonElement> Profile()
        { using var response = await Send("client/session"); response.EnsureSuccessStatusCode(); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
        var input = new AccountLoginRequest("new_user", "RegistrationFixture!234");
        using (var r = await Send("client/session")) check(r.StatusCode == HttpStatusCode.Unauthorized, "client profile requires its own browser session");
        using (var r = await Send("client/desktop", HttpMethod.Post, new ClientDesktopRequest(BrowserLoginProtocol.Secret()), origin))
            check(r.StatusCode == HttpStatusCode.Unauthorized, "client desktop authorization requires a signed-in personal browser session");
        using (var r = await Send("auth/login")) check(r.IsSuccessStatusCode && (await r.Content.ReadAsStringAsync()).Contains("注册账号"), "standalone login exposes public registration entry");
        using (var r = await Send("auth/register", HttpMethod.Post, input)) check(r.StatusCode == HttpStatusCode.Forbidden && accounts.List().Length == 0, "registration rejects missing Origin before creating data");
        using (var r = await Send("auth/register", HttpMethod.Post, input, "https://evil.invalid")) check(r.StatusCode == HttpStatusCode.Forbidden && accounts.List().Length == 0, "registration rejects cross-site Origin");
        using (var r = await Send("auth/register", HttpMethod.Post, new { username = "new_user", password = input.Password, administrator = true, token_id = new string('a', 32), token_limit = 100000 }, origin))
            check(r.StatusCode == HttpStatusCode.BadRequest && accounts.List().Length == 0 && ledger.List().Length == 0, "public registration rejects injected role, quota identity and limit fields");
        using (var r = await Send("auth/register", HttpMethod.Post, input, origin))
        {
            var body = await r.Content.ReadAsStringAsync();
            check(r.IsSuccessStatusCode && body.Contains("/client/") && !body.Contains("access_token"), "registration enters personal page without exposing desktop bearer");
            var cookie = r.Headers.GetValues("Set-Cookie").Single();
            check(cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase) && cookie.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase), "personal browser cookie is HttpOnly and SameSite Strict");
        }
        var account = accounts.List().Single(); var quota = ledger.List().Single();
        check(!account.Administrator && account.Enabled && account.TokenId == quota.Id && !accounts.HasAdministrator, "self-registered user cannot become first administrator");
        check(quota.TokenLimit == 0 && quota.UsedTokens == 0 && quota.Variants.SequenceEqual(new[] { "light", "pro" }), "self registration creates independent zero quota for both variants");
        var profile = await Profile(); var csrf = profile.GetProperty("csrf").GetString()!;
        check(profile.GetProperty("username").GetString() == "new_user" && profile.GetProperty("quota").GetProperty("token_limit").GetInt64() == 0 && !profile.ToString().Contains("password") && !profile.ToString().Contains("access_token"), "personal profile returns only own username, quota and browser session metadata");
        using (var r = await Send("admin/overview")) check(r.StatusCode == HttpStatusCode.Unauthorized, "personal cookie grants no administrator access");
        using (var r = await Send("v1/token", bearer: cookies.GetCookies(endpoint)["aurora_client"]!.Value)) check(r.StatusCode == HttpStatusCode.Unauthorized, "personal cookie is not a desktop bearer credential");
        var desktop = await AccountProtocol.LoginAsync(http, endpoint, input, default);
        check(desktop.Quota.TokenLimit == 0 && accounts.Resolve(desktop.AccessToken) is not null, "zero quota user can authenticate on existing desktop protocol");
        try { ledger.Reserve(accounts.Resolve(desktop.AccessToken), "light", 1); check(false, "zero quota executes"); }
        catch (GatewayFailure failure) { check(failure.Status == 402, "zero quota cannot reserve paid model usage"); }
        using (var r = await Send("auth/register", HttpMethod.Post, new AccountLoginRequest("NEW_USER", input.Password), origin))
            check(r.StatusCode == HttpStatusCode.Conflict && accounts.List().Length == 1 && ledger.List().Length == 1, "case-insensitive duplicate registration creates no orphan quota");
        using (var r = await Send("auth/register", HttpMethod.Post, new AccountLoginRequest("invalid user", "short"), origin)) check(r.StatusCode == HttpStatusCode.BadRequest && ledger.List().Length == 1, "invalid registration creates no quota");
        using (var r = await Send("admin/tokens/" + quota.Id, HttpMethod.Put, new QuotaUpdate(1000))) check(r.StatusCode == HttpStatusCode.Unauthorized, "ordinary user cannot change quota");
        using (var r = await Send("admin/tokens/" + quota.Id, HttpMethod.Put, new QuotaUpdate(1000), bearer: secret)) check(r.IsSuccessStatusCode, "trusted administrator updates initial zero quota");
        var reservation = ledger.Reserve(accounts.Resolve(desktop.AccessToken), "light", 100);
        try { ledger.UpdateLimit(quota.Id, 50); check(false, "limit below reservation"); }
        catch (GatewayFailure failure) { check(failure.Status == 400, "quota adjustment cannot discard active reservations"); }
        ledger.Settle(reservation, 37, new("light", "fixture", "success", 20, 17));
        var changed = ledger.UpdateLimit(quota.Id, 2000);
        check(changed.UsedTokens == 37 && changed.Id == quota.Id && ledger.Activity().Single().ChargedTokens == 37 && accounts.List().Single().TokenId == quota.Id, "quota adjustment preserves binding, cumulative usage and request history");
        profile = await Profile();
        check(profile.GetProperty("quota").GetProperty("token_limit").GetInt64() == 2000 && profile.GetProperty("quota").GetProperty("used_tokens").GetInt64() == 37, "personal page reads current administrator-adjusted quota and usage");
        var browser = app.Services.GetRequiredService<BrowserLoginStore>(); var connectVerifier = BrowserLoginProtocol.Secret(); var connectState = BrowserLoginProtocol.Secret();
        var connection = browser.Start(new("http://127.0.0.1:45679/aurora/callback/", connectState, BrowserLoginProtocol.Challenge(connectVerifier)), "client-connect");
        check(BrowserLoginProtocol.ClientPageUri(endpoint, connection.RequestId).AbsolutePath == "/client/" && BrowserLoginProtocol.ClientPageUri(endpoint).Query == "", "client webpage URI preserves bounded intent and supports plain personal page");
        try { _ = BrowserLoginProtocol.ClientPageUri(endpoint, "invalid&next=evil"); check(false, "invalid client request"); }
        catch (InvalidDataException) { check(true, "client webpage URI rejects malformed authorization identity"); }
        var connectInput = new ClientDesktopRequest(connection.RequestId);
        using (var r = await Send("client/desktop", HttpMethod.Post, connectInput, csrf: csrf)) check(r.StatusCode == HttpStatusCode.Forbidden, "client desktop connection rejects missing browser Origin");
        using (var r = await Send("client/desktop", HttpMethod.Post, connectInput, "https://evil.invalid", csrf)) check(r.StatusCode == HttpStatusCode.Forbidden, "client desktop connection rejects cross-site Origin");
        using (var r = await Send("client/desktop", HttpMethod.Post, connectInput, origin, TokenLedger.Secret())) check(r.StatusCode == HttpStatusCode.Forbidden, "client desktop connection requires personal session CSRF");
        using (var r = await Send("client/desktop", HttpMethod.Post, new { request_id = connection.RequestId, username = "other_user", token_id = quota.Id }, origin, csrf))
            check(r.StatusCode == HttpStatusCode.BadRequest, "client desktop connection cannot override verified account identity or quota");
        string clientRedirect;
        using (var r = await Send("client/desktop", HttpMethod.Post, connectInput, origin, csrf))
        { r.EnsureSuccessStatusCode(); clientRedirect = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirect_uri").GetString()!; }
        check(clientRedirect.EndsWith("&state=" + connectState) && !clientRedirect.Contains(AccountProtocol.SessionPrefix), "client webpage confirmation emits only bound one-time code and state");
        var connectCode = Regex.Match(clientRedirect, "code=([^&]+)").Groups[1].Value;
        try { browser.Exchange(new(connection.RequestId, connectCode, BrowserLoginProtocol.Secret())); check(false, "client bad PKCE"); }
        catch (GatewayFailure) { check(true, "client webpage confirmation cannot bypass PKCE verification"); }
        var connectedReply = browser.Exchange(new(connection.RequestId, connectCode, connectVerifier));
        check(connectedReply.Username == "new_user" && connectedReply.Quota.Id == quota.Id && connectedReply.Quota.UsedTokens == 37, "personal webpage confirmation connects its verified account and preserves actual quota usage");
        using (var r = await Send("client/desktop", HttpMethod.Post, connectInput, origin, csrf)) check(r.StatusCode == HttpStatusCode.Gone, "client webpage confirmation is single-use");
        var expiredConnection = browser.Start(new("http://127.0.0.1:45679/aurora/callback/", connectState, BrowserLoginProtocol.Challenge(connectVerifier)), "client-connect");
        clock.Now += TimeSpan.FromMinutes(6);
        using (var r = await Send("client/desktop", HttpMethod.Post, new ClientDesktopRequest(expiredConnection.RequestId), origin, csrf)) check(r.StatusCode == HttpStatusCode.Gone, "client webpage confirmation rejects expired desktop intent");
        using (var r = await Send("client/logout", HttpMethod.Post, requestOrigin: origin)) check(r.StatusCode == HttpStatusCode.Forbidden, "personal logout requires CSRF");
        using (var r = await Send("client/logout", HttpMethod.Post, requestOrigin: "https://evil.invalid", csrf: csrf)) check(r.StatusCode == HttpStatusCode.Forbidden, "personal logout rejects cross-origin request despite CSRF");
        using (var r = await Send("client/logout", HttpMethod.Post, requestOrigin: origin, csrf: csrf)) check(r.StatusCode == HttpStatusCode.NoContent, "personal logout revokes current browser session");
        using (var r = await Send("client/session")) check(r.StatusCode == HttpStatusCode.Unauthorized && accounts.Resolve(desktop.AccessToken) is not null, "website logout preserves independently issued desktop session");
        async Task Login()
        { using var response = await Send("auth/login", HttpMethod.Post, input, origin); response.EnsureSuccessStatusCode(); }
        await Login(); var resetCsrf = (await Profile()).GetProperty("csrf").GetString()!;
        var resetConnection = browser.Start(new("http://127.0.0.1:45679/aurora/callback/", connectState, BrowserLoginProtocol.Challenge(connectVerifier)), "client-connect");
        accounts.Update(account.Id, new(Password: "RevisedRegistration!234"));
        using (var r = await Send("client/desktop", HttpMethod.Post, new ClientDesktopRequest(resetConnection.RequestId), origin, resetCsrf))
            check(r.StatusCode == HttpStatusCode.Unauthorized && browser.PageCsrf(resetConnection.RequestId).Length == 43, "client desktop confirmation rejects revoked account version before consuming authorization");
        using (var r = await Send("client/session")) check(r.StatusCode == HttpStatusCode.Unauthorized, "password reset invalidates existing personal browser cookie");
        input = new("new_user", "RevisedRegistration!234"); await Login(); accounts.Update(account.Id, new(Enabled: false));
        using (var r = await Send("client/session")) check(r.StatusCode == HttpStatusCode.Unauthorized, "account disable invalidates personal browser session");
        accounts.Update(account.Id, new(Enabled: true)); await Login();
        clock.Now += TimeSpan.FromHours(9);
        using (var r = await Send("client/session")) check(r.StatusCode == HttpStatusCode.Unauthorized, "personal browser session expires after eight hours");
        await Login();
        var restartedAccess = new ClientAccess(accounts, clock); var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = "aurora_client=" + cookies.GetCookies(endpoint)["aurora_client"]!.Value;
        try { restartedAccess.Profile(context); check(false, "restart browser session"); }
        catch (GatewayFailure failure) { check(failure.Status == 401, "restart does not inherit in-memory personal browser cookies"); }
        ledger.Revoke(quota.Id);
        using (var r = await Send("client/session")) check(r.StatusCode == HttpStatusCode.Unauthorized, "revoked quota invalidates personal browser session");
        var restored = new AccountStore(directory, ledger, clock);
        check(restored.List().Single().Username == "new_user" && !restored.List().Single().Administrator && !File.ReadAllText(Path.Combine(directory, "accounts.json")).Contains(input.Password), "registration persists only password hash and explicit ordinary role");
        var store = app.Services.GetRequiredService<BrowserLoginStore>(); var verifier = BrowserLoginProtocol.Secret(); var state = BrowserLoginProtocol.Secret();
        var pending = store.Start(new("http://127.0.0.1:45678/aurora/callback/", state, BrowserLoginProtocol.Challenge(verifier)), "signup-desktop");
        using (var r = await Send("auth/desktop/register", HttpMethod.Post, new BrowserLoginAuthorize(pending.RequestId, BrowserLoginProtocol.Secret(), "desktop_new", "DesktopSignup!234"), origin))
            check(r.StatusCode == HttpStatusCode.Forbidden && accounts.List().Length == 1, "desktop registration validates bound CSRF before creating account");
        string redirect;
        using (var r = await Send("auth/desktop/register", HttpMethod.Post, new BrowserLoginAuthorize(pending.RequestId, store.PageCsrf(pending.RequestId), "desktop_new", "DesktopSignup!234"), origin))
        { r.EnsureSuccessStatusCode(); redirect = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirect_uri").GetString()!; }
        var code = Regex.Match(redirect, "code=([^&]+)").Groups[1].Value;
        var registeredDesktop = store.Exchange(new(pending.RequestId, code, verifier));
        check(registeredDesktop.Username == "desktop_new" && registeredDesktop.Quota.TokenLimit == 0 && registeredDesktop.Quota.Id != quota.Id, "desktop registration returns original PKCE flow with distinct zero quota");
        check((await Profile()).GetProperty("username").GetString() == "desktop_new", "desktop registration also signs in personal webpage");
        for (var i = 0; i < 5; i++) accounts.Register(new("rate_user_" + i, "RateFixture!234"), "limited-register");
        try { accounts.Register(new("rate_user_extra", "RateFixture!234"), "limited-register"); check(false, "registration unlimited"); }
        catch (GatewayFailure failure) { check(failure.Status == 429, "registration limits each source to five attempts per hour"); }
        await app.StopAsync();
        var failDirectory = Path.Combine(root, "registration-failure"); using var failLedger = new TokenLedger(failDirectory); var failAccounts = new AccountStore(failDirectory, failLedger);
        Directory.CreateDirectory(Path.Combine(failDirectory, "accounts.json"));
        try { failAccounts.Register(new("failure_user", "FailureFixture!234"), "fixture"); check(false, "failed account commit"); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        { check(failLedger.List().Length == 0 && failAccounts.List().Length == 0, "failed account commit compensates unused registration quota"); }
        var persistDirectory = Path.Combine(root, "zero-quota-persist");
        using (var persistent = new TokenLedger(persistDirectory)) persistent.Issue(new("zero", 0, 365, ["light", "pro"]));
        using (var persistent = new TokenLedger(persistDirectory)) check(persistent.List().Single().TokenLimit == 0, "zero quota survives ledger restart without reset");
    }
    private sealed class Clock : TimeProvider
    { public DateTimeOffset Now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
}
