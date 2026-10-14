using System.Net;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public static class BrowserLoginSite
{
    public static void Map(WebApplication app)
    {
        static string Resource(string name)
        {
            using var stream = typeof(BrowserLoginSite).Assembly.GetManifestResourceStream("Aurora.Gateway.Auth." + name)!;
            return new StreamReader(stream).ReadToEnd();
        }
        var page = Resource("index.html"); var expired = Resource("expired.html");
        static void Security(HttpContext context) => context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        app.MapGet("/auth/login", (HttpContext context) =>
        {
            Security(context); return Results.Content(page.Replace("{{request}}", "").Replace("{{csrf}}", ""), "text/html; charset=utf-8");
        });
        app.MapGet("/auth/desktop", (HttpContext context, BrowserLoginStore store) =>
        {
            Security(context);
            var id = context.Request.Query["request"].ToString();
            try
            {
                var csrf = store.PageCsrf(id);
                return Results.Content(page.Replace("{{request}}", WebUtility.HtmlEncode(id)).Replace("{{csrf}}", WebUtility.HtmlEncode(csrf)), "text/html; charset=utf-8");
            }
            catch (GatewayFailure failure) when (failure.Status == 410) { return Results.Content(expired, "text/html; charset=utf-8", statusCode: 410); }
        });
        app.MapGet("/client", (HttpContext context) => { Security(context); return Results.Content(Resource("client.html"), "text/html; charset=utf-8"); });
        foreach (var (file, type) in new[] { ("app.js", "text/javascript; charset=utf-8"), ("client.js", "text/javascript; charset=utf-8"), ("charts.mjs", "text/javascript; charset=utf-8"), ("usage-source.mjs", "text/javascript; charset=utf-8"), ("logo-motion.js", "text/javascript; charset=utf-8"), ("stars.js", "text/javascript; charset=utf-8"), ("style.css", "text/css; charset=utf-8"), ("client.css", "text/css; charset=utf-8") })
        {
            var content = Resource(file); app.MapGet("/auth/" + file, () => Results.Content(content, type));
        }
        app.MapPost("/v1/browser-login/start", (HttpContext context, BrowserLoginStart request, BrowserLoginStore store) =>
            Results.Json(store.Start(request, context.Connection.RemoteIpAddress?.ToString() ?? "unknown"), JsonData.Options));
        foreach (var mode in new[] { "login", "register" })
        {
            var register = mode == "register";
            app.MapPost("/auth/desktop/" + mode, (HttpContext context, BrowserLoginAuthorize request, BrowserLoginStore store, ClientAccess access) =>
            {
                var result = store.AuthorizeAccount(request, context.Connection.RemoteIpAddress?.ToString() ?? "unknown", register);
                access.SignIn(context, result.Identity); return Results.Json(new { redirect_uri = result.RedirectUri }, JsonData.Options);
            });
            app.MapPost("/auth/" + mode, (HttpContext context, AccountLoginRequest request, AccountStore accounts, ClientAccess access) =>
            {
                var source = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var identity = register ? accounts.Register(request, source) : accounts.AuthenticateDesktop(request, source);
                access.SignIn(context, identity); return Results.Json(new { redirect_uri = "/client/" }, JsonData.Options);
            });
        }
        app.MapGet("/client/session", (HttpContext context, ClientAccess access) => Results.Json(access.Profile(context), JsonData.Options));
        app.MapPut("/client/reminder", (HttpContext context, ReminderUpdate request, ClientAccess access, TokenLedger ledger) => Results.Json(access.UpdateReminder(context, ledger, request), JsonData.Options));
        app.MapGet("/client/usage", (HttpContext context, ClientAccess access, TokenLedger ledger) => Results.Json(access.Usage(context, ledger), JsonData.Options));
        app.MapGet("/client/keys", (HttpContext context, ClientAccess access, ApiKeyStore keys) => Results.Json(keys.List(access.ReadIdentity(context)), JsonData.Options));
        app.MapPost("/client/keys", (HttpContext context, CreateApiKeyRequest request, ClientAccess access, ApiKeyStore keys) => Results.Json(keys.Create(access.CommandIdentity(context), request), JsonData.Options));
        app.MapDelete("/client/keys/{id}", (HttpContext context, string id, ClientAccess access, ApiKeyStore keys) => { keys.Revoke(access.CommandIdentity(context), id); return Results.NoContent(); });
        app.MapPost("/client/desktop", (HttpContext context, ClientDesktopRequest request, ClientAccess access, BrowserLoginStore store) =>
            Results.Json(new { redirect_uri = store.AuthorizeIdentity(request.RequestId, access.CommandIdentity(context)).RedirectUri }, JsonData.Options));
        app.MapPost("/client/logout", (HttpContext context, ClientAccess access) => { access.Logout(context); return Results.NoContent(); });
        app.MapPost("/v1/browser-login/exchange", (BrowserLoginExchange request, BrowserLoginStore store) => Results.Json(store.Exchange(request), JsonData.Options));
    }
}
public sealed record ClientDesktopRequest(string RequestId);
