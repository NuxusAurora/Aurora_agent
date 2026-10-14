using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class TokenReminderChecks
{
    public static async Task RunAsync(string root, Action<bool, string> check)
    {
        var directory = Path.Combine(root, "reminder-http"); var provider = new Provider();
        await using (var app = Aurora.Gateway.Program.Build(new(directory, TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/")), upstream: provider))
        {
            app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0");
            var ledger = app.Services.GetRequiredService<TokenLedger>(); var accounts = app.Services.GetRequiredService<AccountStore>();
            var own = ledger.Issue(new("reminder owner", 1, 90, ["light", "pro"]));
            var other = ledger.Issue(new("other", 100, 90, ["light"]));
            accounts.Create(new("reminder_user", "ReminderFixture!234", own.Info.Id));
            var identity = accounts.AuthenticateDesktop(new("reminder_user", "ReminderFixture!234"), "fixture");
            var desktop = accounts.IssueSession(identity);
            var key = app.Services.GetRequiredService<ApiKeyStore>().Create(identity, new("reminder key"));
            await app.StartAsync(); var endpoint = new Uri(app.Urls.Single()); var origin = endpoint.GetLeftPart(UriPartial.Authority);
            using var browser = new HttpClient(new SocketsHttpHandler { UseProxy = false, CookieContainer = new(), AllowAutoRedirect = false }) { BaseAddress = endpoint };
            using var anonymous = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false }) { BaseAddress = endpoint };
            async Task<HttpResponseMessage> Send(HttpClient client, string path, HttpMethod method, object? body = null, string? csrf = null, string? bearer = null, string? source = null)
            {
                using var request = new HttpRequestMessage(method, path);
                if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: JsonData.Options);
                if (csrf is not null) request.Headers.Add("X-CSRF-Token", csrf);
                if (source is not null) request.Headers.Add("Origin", source);
                if (bearer is not null) request.Headers.Authorization = new("Bearer", bearer);
                return await client.SendAsync(request);
            }
            using (var r = await Send(anonymous, "client/reminder", HttpMethod.Put, new ReminderUpdate(40), source: origin))
                check(r.StatusCode == HttpStatusCode.Unauthorized, "anonymous cannot change reminder");
            using (var r = await Send(browser, "auth/login", HttpMethod.Post, new AccountLoginRequest("reminder_user", "ReminderFixture!234"), source: origin)) r.EnsureSuccessStatusCode();
            using var session = await browser.GetAsync("client/session");
            var profile = await session.Content.ReadFromJsonAsync<JsonElement>(); var csrf = profile.GetProperty("csrf").GetString()!;
            check(profile.GetProperty("reminder_threshold").GetInt64() == 10000, "existing/default reminder is 10000 tokens");
            using (var r = await Send(browser, "client/reminder", HttpMethod.Put, new ReminderUpdate(50), source: origin))
                check(r.StatusCode == HttpStatusCode.Forbidden, "reminder write requires CSRF");
            using (var r = await Send(browser, "client/reminder", HttpMethod.Put, new ReminderUpdate(50), csrf, source: "https://other.invalid"))
                check(r.StatusCode == HttpStatusCode.Forbidden, "reminder write requires same Origin");
            foreach (var invalid in new object[] { new ReminderUpdate(-1), new ReminderUpdate(1_000_000_000_001), new { reminder_threshold = 1.5 }, new { }, new { reminder_threshold = 80, token_id = other.Info.Id } })
            {
                using var r = await Send(browser, "client/reminder", HttpMethod.Put, invalid, csrf, source: origin);
                check(r.StatusCode == HttpStatusCode.BadRequest, "invalid/foreign reminder contract rejected " + invalid);
            }
            using (var r = await Send(browser, "client/reminder?token_id=" + other.Info.Id, HttpMethod.Put, new ReminderUpdate(75), csrf, source: origin))
            {
                r.EnsureSuccessStatusCode(); var info = await r.Content.ReadFromJsonAsync<TokenReminderSnapshot>(JsonData.Options);
                check(info?.Quota.Id == own.Info.Id && info.ReminderThreshold == 75 && info.Quota.TokenLimit == 1 && info.Quota.UsedTokens == 0, "personal setting changes only authenticated reminder, never quota or usage");
            }
            check(ledger.Inspect(other.Token).ReminderThreshold == 10000, "other account reminder remains isolated");
            foreach (var bearer in new[] { desktop.AccessToken, key.Key, own.Token })
            {
                var info = await new GatewayClient(anonymous, endpoint, bearer).InspectTokenReminderAsync(default);
                check(info?.ReminderThreshold == 75, "desktop/key/legacy snapshot shares owner reminder");
            }
            using (var r = await Send(anonymous, "v1/token", HttpMethod.Get, bearer: desktop.AccessToken))
                check(!(await r.Content.ReadAsStringAsync()).Contains("reminder_threshold"), "legacy quota/login JSON retains its strict original shape");
            var input = new GatewayRequest("hello", "pro", DesktopState.Initial, new(0, 0, 1600, 1000), new string('x', 100000), "", "", []);
            using (var r = await Send(anonymous, "v1/plan", HttpMethod.Post, input, bearer: key.Key))
                check(r.IsSuccessStatusCode && provider.Calls == 1 && provider.Output == 98765 && provider.InputLength > 100000,
                    "one-token account accepts full long context and provider output maximum");
            var settled = ledger.Inspect(own.Token);
            check(settled.UsedTokens == 37 && settled.ReservedTokens == 0, "last low-balance request settles all actual usage even beyond quota");
            using (var r = await Send(anonymous, "v1/plan", HttpMethod.Post, input, bearer: desktop.AccessToken))
                check(r.StatusCode == HttpStatusCode.PaymentRequired && provider.Calls == 1, "exhausted account stops additional paid requests");
            using (var r = await Send(browser, "client/reminder", HttpMethod.Put, new ReminderUpdate(0), csrf, source: origin))
                check(r.IsSuccessStatusCode && ledger.Inspect(own.Token).ReminderThreshold == 0 && ledger.Inspect(own.Token).UsedTokens == 37, "zero disables reminder without granting credit or clearing usage");
            ledger.UpdateLimit(own.Info.Id, 100);
            provider.Fail = true;
            using (var r = await Send(anonymous, "v1/plan", HttpMethod.Post, input, bearer: desktop.AccessToken))
                check(r.StatusCode == HttpStatusCode.BadGateway, "uncertain low balance provider failure remains explicit");
            check(ledger.Inspect(own.Token).UsedTokens == 100 && ledger.Inspect(own.Token).ReservedTokens == 0 && ledger.Activity().First().Estimated,
                "unknown usage settles only admitted reservation with estimated marker");
            await app.StopAsync();
        }
        using (var restored = new TokenLedger(directory))
        {
            var info = restored.List().Single(t => t.Label == "reminder owner");
            check(info.ReminderThreshold == 0 && info.UsedTokens == 100 && info.ReservedTokens == 0, "reminder and actual/estimated usage persist across restart");
        }
        var legacyDir = Path.Combine(root, "reminder-legacy"); string legacy;
        using (var ledger = new TokenLedger(legacyDir)) legacy = ledger.Issue(new("legacy fixture", 100, 90, ["light"])).Token;
        var file = Path.Combine(legacyDir, "tokens.json");
        var data = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsArray(); data[0]!.AsObject().Remove("reminder_threshold"); File.WriteAllText(file, data.ToJsonString());
        using (var ledger = new TokenLedger(legacyDir))
        {
            check(ledger.Inspect(legacy).ReminderThreshold == 10000, "old ledger without reminder field loads without migration or resetting usage");
            var pending = ledger.ReserveRequest(ledger.Resolve(legacy), "light", 100000);
            check(pending.Amount == 100, "estimate reserves at most available quota without a minimum");
            try { ledger.ReserveRequest(ledger.Resolve(legacy), "light", 1); check(false, "duplicate reservation"); }
            catch (GatewayFailure failure) { check(failure.Status == 429, "low quota still admits only one concurrent request"); }
        }
        using (var ledger = new TokenLedger(legacyDir)) check(ledger.Inspect(legacy).UsedTokens == 100 && ledger.Inspect(legacy).ReservedTokens == 0,
            "interrupted low quota reservation settles once after restart, without replay");
    }
    private sealed class Provider : HttpMessageHandler
    {
        public int Calls; public long Output; public int InputLength; public bool Fail;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply(output: 98765);
            Calls++; using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation));
            Output = body.RootElement.GetProperty("max_tokens").GetInt64(); InputLength = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!.Length;
            if (Fail) return new(HttpStatusCode.BadGateway);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = "stop", message = new { content = "{\"reply\":\"hello\",\"actions\":[]}" } } }, usage = new { prompt_tokens = 20, completion_tokens = 17, total_tokens = 37 } }) };
        }
    }
}
