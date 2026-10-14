using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class BrowserLoginChecks
{
    internal static async Task RunAsync(string root, Action<bool, string> check)
    {
        var clock = new TestClock();
        await using var app = Aurora.Gateway.Program.Build(new(Path.Combine(root, "browser-auth"), TokenLedger.Secret(), null, new("https://provider.invalid/")), clock: clock);
        app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
        using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false });
        var endpoint = new Uri(app.Urls.Single()); var accounts = app.Services.GetRequiredService<AccountStore>(); var store = app.Services.GetRequiredService<BrowserLoginStore>();
        using (var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "auth/login")))
        {
            request.Headers.Host = "111.229.103.70";
            request.Headers.Add("X-Forwarded-Proto", "https");
            request.Headers.Add("X-Forwarded-For", "198.51.100.12");
            using var response = await http.SendAsync(request);
            check(response.StatusCode == HttpStatusCode.OK, "trusted loopback proxy supports public HTTPS browser login");
        }
        using (var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "admin/")))
        {
            request.Headers.Host = "111.229.103.70";
            request.Headers.Add("X-Forwarded-Proto", "https");
            request.Headers.Add("X-Forwarded-For", "198.51.100.12");
            using var response = await http.SendAsync(request);
            check(response.StatusCode == HttpStatusCode.Unauthorized, "forwarded public clients cannot access loopback administrator entry");
        }
        var quota = app.Services.GetRequiredService<TokenLedger>().Issue(new("browser fixture", 100000, 90, ["light", "pro"]));
        var account = accounts.Create(new("browser_user", "BrowserFixture!234", quota.Info.Id));
        var verifier = BrowserLoginProtocol.Secret(); var state = BrowserLoginProtocol.Secret();
        BrowserLoginStart Start(string? callback = null) => new(callback ?? "http://127.0.0.1:45873/aurora/callback/", state, BrowserLoginProtocol.Challenge(verifier));
        async Task<bool> Rejected(Func<Task> action)
        { try { await action(); return false; } catch (Exception error) when (error is InvalidOperationException or ArgumentException or GatewayFailure) { return true; } }
        check(await Rejected(() => BrowserLoginProtocol.StartAsync(http, endpoint, Start("https://evil.invalid/callback/"), default)), "browser arbitrary callback rejected");
        check(await Rejected(() => BrowserLoginProtocol.StartAsync(http, endpoint, Start("http://localhost:45873/aurora/callback/"), default)), "browser callback requires literal loopback IP");
        foreach (var callback in new[] { "http://127.0.0.1:80/aurora/callback/", "http://127.0.0.1:45873/aurora/callback/?next=x", "http://127.0.0.1:45873/other/", "http://user@127.0.0.1:45873/aurora/callback/" })
            check(await Rejected(() => BrowserLoginProtocol.StartAsync(http, endpoint, Start(callback), default)), "browser invalid callback form rejected: " + callback);
        var started = await BrowserLoginProtocol.StartAsync(http, endpoint, Start(), default);
        var csrf = store.PageCsrf(started.RequestId); var authUri = BrowserLoginProtocol.AuthorizationUri(endpoint, started.RequestId);
        using (var page = await http.GetAsync(authUri))
        {
            var html = await page.Content.ReadAsStringAsync();
            check(page.IsSuccessStatusCode && html.Contains(csrf) && html.Contains("登录并返回 Aurora"), "browser page carries bound CSRF and explicit desktop consent");
            check(page.Headers.GetValues("Referrer-Policy").Single() == "no-referrer" && page.Headers.Contains("Content-Security-Policy"), "browser authorization page prevents referer leak and framing");
        }
        async Task<HttpResponseMessage> Authorize(string id, string nonce, string password = "BrowserFixture!234", string? origin = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "auth/desktop/login"))
            { Content = JsonContent.Create(new BrowserLoginAuthorize(id, nonce, "browser_user", password), options: JsonData.Options) };
            if (origin is not null) request.Headers.Add("Origin", origin); return await http.SendAsync(request);
        }
        using (var cross = await Authorize(started.RequestId, csrf, origin: "https://evil.invalid")) check(cross.StatusCode == HttpStatusCode.Forbidden, "browser cross-origin login rejected");
        using (var missing = await Authorize(started.RequestId, csrf)) check(missing.StatusCode == HttpStatusCode.Forbidden, "browser missing origin rejected");
        using (var badCsrf = await Authorize(started.RequestId, BrowserLoginProtocol.Secret(), origin: endpoint.GetLeftPart(UriPartial.Authority))) check(badCsrf.StatusCode == HttpStatusCode.Forbidden, "browser wrong CSRF rejected");
        using (var wrong = await Authorize(started.RequestId, csrf, "IncorrectFixture!234", endpoint.GetLeftPart(UriPartial.Authority))) check(wrong.StatusCode == HttpStatusCode.Unauthorized, "browser wrong password leaves flow retryable");
        string redirect;
        using (var valid = await Authorize(started.RequestId, csrf, origin: endpoint.GetLeftPart(UriPartial.Authority)))
        { var json = JsonDocument.Parse(await valid.Content.ReadAsStringAsync()); redirect = json.RootElement.GetProperty("redirect_uri").GetString()!; }
        var code = Regex.Match(redirect, @"code=([^&]+)").Groups[1].Value;
        check(redirect.EndsWith("&state=" + state) && !redirect.Contains(AccountProtocol.SessionPrefix), "browser redirect contains only one-time code and original state");
        var diskBefore = File.ReadAllText(Path.Combine(root, "browser-auth", "accounts.json"));
        check(!diskBefore.Contains("BrowserFixture!234") && !diskBefore.Contains(code) && diskBefore.Contains("\"sessions\": []"), "browser password and code never persist and authorization issues no session");
        check(await Rejected(() => BrowserLoginProtocol.ExchangeAsync(http, endpoint, new(started.RequestId, code, BrowserLoginProtocol.Secret()), default)), "browser incorrect PKCE cannot redeem intercepted code");
        var result = await BrowserLoginProtocol.ExchangeAsync(http, endpoint, new(started.RequestId, code, verifier), default);
        check(result.Username == "browser_user" && result.Quota.Id == quota.Info.Id && app.Services.GetRequiredService<TokenLedger>().Inspect(accounts.Resolve(result.AccessToken)).Id == quota.Info.Id, "browser exchange binds existing real quota");
        check(await Rejected(() => BrowserLoginProtocol.ExchangeAsync(http, endpoint, new(started.RequestId, code, verifier), default)), "browser authorization code cannot replay");
        using (var usedPage = await http.GetAsync(authUri)) check(usedPage.StatusCode == HttpStatusCode.Gone && (await usedPage.Content.ReadAsStringAsync()).Contains("重新打开登录网页"), "used authorization URL displays actionable expired page");
        var other = store.Start(Start(), "unit"); var target = store.Authorize(new(other.RequestId, store.PageCsrf(other.RequestId), "browser_user", "BrowserFixture!234"), "unit");
        var expiredCode = Regex.Match(target, @"code=([^&]+)").Groups[1].Value; clock.Advance(TimeSpan.FromMinutes(2));
        check(await Rejected(() => Task.Run(() => store.Exchange(new(other.RequestId, expiredCode, verifier)))), "browser code expires after one minute");
        var expired = store.Start(Start(), "unit"); clock.Advance(TimeSpan.FromMinutes(6));
        check(await Rejected(() => Task.Run(() => store.PageCsrf(expired.RequestId))), "browser authorization expires after five minutes");
        var revoked = store.Start(Start(), "unit"); target = store.Authorize(new(revoked.RequestId, store.PageCsrf(revoked.RequestId), "browser_user", "BrowserFixture!234"), "unit");
        var revokedCode = Regex.Match(target, @"code=([^&]+)").Groups[1].Value; accounts.Update(account.Id, new(Password: "ResetFixture!234"));
        check(await Rejected(() => Task.Run(() => store.Exchange(new(revoked.RequestId, revokedCode, verifier)))), "browser password reset between authorize and exchange invalidates result");
        accounts.Update(account.Id, new(Password: "BrowserFixture!234"));
        var disabled = store.Start(Start(), "unit"); target = store.Authorize(new(disabled.RequestId, store.PageCsrf(disabled.RequestId), "browser_user", "BrowserFixture!234"), "unit");
        accounts.Update(account.Id, new(Enabled: false));
        check(await Rejected(() => Task.Run(() => store.Exchange(new(disabled.RequestId, Regex.Match(target, @"code=([^&]+)").Groups[1].Value, verifier)))), "browser account disable before exchange invalidates authorization");
        accounts.Update(account.Id, new(Enabled: true));
        var role = store.Start(Start(), "unit"); target = store.Authorize(new(role.RequestId, store.PageCsrf(role.RequestId), "browser_user", "BrowserFixture!234"), "unit");
        accounts.Update(account.Id, new(Administrator: true));
        check(await Rejected(() => Task.Run(() => store.Exchange(new(role.RequestId, Regex.Match(target, @"code=([^&]+)").Groups[1].Value, verifier)))), "browser role revision before exchange invalidates authorization");
        var failedQuota = store.Start(Start(), "unit"); target = store.Authorize(new(failedQuota.RequestId, store.PageCsrf(failedQuota.RequestId), "browser_user", "BrowserFixture!234"), "unit");
        app.Services.GetRequiredService<TokenLedger>().Revoke(quota.Info.Id);
        check(await Rejected(() => Task.Run(() => store.Exchange(new(failedQuota.RequestId, Regex.Match(target, @"code=([^&]+)").Groups[1].Value, verifier)))), "browser quota revocation before exchange blocks session issuance");
        for (var i = 0; i < 20; i++) store.Start(Start(), "limited");
        check(await Rejected(() => Task.Run(() => store.Start(Start(), "limited"))), "browser authorization creation is source-rate-limited");
        // Fresh real-time server for the actual client listener and two independent flows.
        await using var realApp = Aurora.Gateway.Program.Build(new(Path.Combine(root, "browser-loopback"), TokenLedger.Secret(), null, new("https://provider.invalid/")));
        realApp.Urls.Clear(); realApp.Urls.Add("http://127.0.0.1:0"); await realApp.StartAsync(); var realEndpoint = new Uri(realApp.Urls.Single());
        var realAccounts = realApp.Services.GetRequiredService<AccountStore>(); var realQuota = realApp.Services.GetRequiredService<TokenLedger>().Issue(new("callback fixture",100000,90,["light","pro"]));
        realAccounts.Create(new("callback_user", "CallbackFixture!234", realQuota.Info.Id));
        async Task Complete(Uri url, bool forged = false)
        {
            var id = url.Query.Split('=')[1]; var realStore = realApp.Services.GetRequiredService<BrowserLoginStore>();
            var uri = realStore.Authorize(new(id, realStore.PageCsrf(id), "callback_user", "CallbackFixture!234"), "callback");
            if (forged)
            {
                using var bad = await http.GetAsync(uri[..uri.IndexOf("&state=", StringComparison.Ordinal)] + "&state=" + BrowserLoginProtocol.Secret());
                check(bad.StatusCode == HttpStatusCode.BadRequest, "browser callback rejects forged state without consuming valid code");
            }
            using var response = await http.GetAsync(uri); check(response.IsSuccessStatusCode, "browser receives exchanged completion page");
        }
        var opened = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clientLogin = BrowserAccountLogin.LoginAsync(http, realEndpoint, default, uri => opened.SetResult(uri)); var openedUri = await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
        check(openedUri.AbsolutePath == "/client/" && BrowserLoginProtocol.ValidSecret(openedUri.Query.Split('=')[1]), "desktop account entry opens personal client webpage with bound authorization request");
        await Complete(openedUri, true); var clientResult = await clientLogin;
        check(clientResult.Username == "callback_user" && clientResult.Quota.Id == realQuota.Info.Id, "real client listener returns authenticated HTTP result");
        var one = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously); var two = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancel = new CancellationTokenSource();
        var first = BrowserAccountLogin.LoginAsync(http, realEndpoint, cancel.Token, uri => one.SetResult(uri));
        var second = BrowserAccountLogin.LoginAsync(http, realEndpoint, default, uri => two.SetResult(uri));
        var firstUri = await one.Task; var secondUri = await two.Task;
        check(firstUri != secondUri, "two browser flows have independent authorization state");
        var canceledRedirect = realApp.Services.GetRequiredService<BrowserLoginStore>().Authorize(new(firstUri.Query.Split('=')[1], realApp.Services.GetRequiredService<BrowserLoginStore>().PageCsrf(firstUri.Query.Split('=')[1]), "callback_user", "CallbackFixture!234"), "callback");
        cancel.Cancel(); try { await first; check(false, "cancel must throw"); } catch (OperationCanceledException) { check(true, "browser cancellation ends pending listener"); }
        try { using var unreachable = await http.GetAsync(canceledRedirect); check(false, "closed listener must be unreachable"); } catch (HttpRequestException) { check(true, "browser cancellation releases callback port"); }
        await Complete(secondUri); check((await second).Username == "callback_user", "canceling one flow preserves another flow");
        await realApp.StopAsync(); await app.StopAsync();
    }
    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan time) => _now += time;
    }
}
