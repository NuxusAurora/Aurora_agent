using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public static class AdminSite
{
    public static void Map(WebApplication app)
    {
        foreach (var (path, file, type) in new[] { ("/admin", "index.html", "text/html; charset=utf-8"), ("/admin/app.js", "app.js", "text/javascript; charset=utf-8"),
            ("/admin/style.css", "style.css", "text/css; charset=utf-8"), ("/admin/logo.svg", "logo.svg", "image/svg+xml") })
        {
            using var stream = typeof(AdminSite).Assembly.GetManifestResourceStream("Aurora.Gateway.Admin." + file)!;
            var content = new StreamReader(stream).ReadToEnd();
            if (file == "index.html" && Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE") == "true")
                content = content.Replace("<head>", "<head><meta name=\"aurora-space-only\" content=\"true\">")
                    .Replace("id=\"new-account\"", "id=\"new-account\" hidden");
            app.MapGet(path, () => Results.Content(content, type));
        }
        app.MapPost("/admin/login-ticket", (AdminAccess access) => Results.Json(access.Ticket(), JsonData.Options));
        app.MapGet("/admin/setup-status", (AccountStore accounts) => new { needs_setup = !accounts.HasAdministrator });
        app.MapPost("/admin/bootstrap", (HttpContext context, BootstrapRequest request, AdminAccess access) => Results.Json(access.Bootstrap(context, request), JsonData.Options));
        app.MapPost("/admin/setup", (HttpContext context, AccountLoginRequest request, AdminAccess access) => Results.Json(access.Setup(context, request), JsonData.Options));
        app.MapPost("/admin/login", (HttpContext context, AccountLoginRequest request, AdminAccess access) => Results.Json(access.Login(context, request), JsonData.Options));
        app.MapGet("/admin/session", (HttpContext context) => new { csrf = context.Items["admin_csrf"], account_id = (context.Items["admin_identity"] as AdministratorIdentity)?.Id, username = (context.Items["admin_identity"] as AdministratorIdentity)?.Username,
            unified_space = Environment.GetEnvironmentVariable("AURORA_UNIFIED_SPACE") == "true", setup = context.Items["admin_identity"] is null });
        app.MapGet("/admin/accounts", (AccountStore accounts) => Results.Json(accounts.List(), JsonData.Options));
        app.MapPost("/admin/accounts", (CreateAccountRequest request, AccountStore accounts) => Results.Json(accounts.Create(request), JsonData.Options));
        app.MapPut("/admin/accounts/{id}", (string id, AccountUpdate request, AccountStore accounts) => Results.Json(accounts.Update(id, request), JsonData.Options));
        app.MapPost("/admin/logout", (HttpContext context, AdminAccess access) => { access.Logout(context); return Results.NoContent(); });
        app.MapGet("/admin/provider", (ProviderSettings provider) => provider.Status());
        app.MapPut("/admin/provider", (ProviderUpdate update, ProviderSettings provider) => ProviderCommand(() => { provider.Update(update); return provider.Status(); }));
        app.MapPost("/admin/provider/models", async (ProviderConnectionUpdate candidate, ProviderSettings provider, ProviderModels models, HttpContext context) =>
            Results.Json(await models.ListAsync(ProviderCommand(() => provider.Candidate(candidate)), context.RequestAborted), JsonData.Options));
        app.MapGet("/admin/overview", (TokenLedger ledger, ProviderSettings provider) => Results.Json(new
        {
            provider = provider.Status(), tokens = ledger.List(), activity = ledger.Activity(), at = DateTimeOffset.UtcNow
        }, JsonData.Options));
    }
    private static T ProviderCommand<T>(Func<T> command)
    {
        try { return command(); }
        catch (ArgumentException error) { throw new GatewayFailure(400, "invalid_provider", error.Message); }
    }
}
