using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public static class Program
{
    public static async Task Main(string[] args)
    {
        try { await Build(GatewayOptions.FromEnvironment(), args).RunAsync(); }
        catch { Console.Error.WriteLine("网关启动失败。请检查配置、账本和单实例状态；未输出凭据或请求内容。"); Environment.ExitCode = 1; }
    }
    public static WebApplication Build(GatewayOptions options, string[]? args = null, HttpMessageHandler? upstream = null, TimeProvider? clock = null)
    {
        var builder = WebApplication.CreateBuilder(args ?? []);
        builder.Logging.ClearProviders(); // Self-use gateway never logs request bodies or bearer credentials.
        builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("AURORA_GATEWAY_URLS") ?? "http://127.0.0.1:5285");
        // Conversation length is decided by the provider. Auth/admin routes set their own small body limits.
        builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = null);
        builder.Services.ConfigureHttpJsonOptions(json =>
        {
            json.SerializerOptions.PropertyNamingPolicy = JsonData.Options.PropertyNamingPolicy;
            json.SerializerOptions.UnmappedMemberHandling = JsonData.Options.UnmappedMemberHandling;
            json.SerializerOptions.PropertyNameCaseInsensitive = false;
        });
        var identityUrl = Environment.GetEnvironmentVariable("AURORA_IDENTITY_URL");
        var shared = identityUrl is null ? null : new SharedIdentity(identityUrl, Environment.GetEnvironmentVariable("AURORA_MAC_FEDERATION_KEY") ?? "");
        if (shared is not null) builder.Services.AddSingleton(shared);
        if (shared is null)
        {
        builder.Services.AddSingleton(_ => new TokenLedger(options.DataDirectory, clock));

        builder.Services.AddSingleton(sp => new AccountStore(options.DataDirectory, sp.GetRequiredService<TokenLedger>(), clock));
        builder.Services.AddSingleton(sp => new ApiKeyStore(options.DataDirectory, sp.GetRequiredService<AccountStore>(), sp.GetRequiredService<TokenLedger>(), clock));
        builder.Services.AddSingleton<GatewayCredentials>();
        builder.Services.AddSingleton(sp => new BrowserLoginStore(sp.GetRequiredService<AccountStore>(), clock));
        builder.Services.AddSingleton(sp => new ClientAccess(sp.GetRequiredService<AccountStore>(), clock));
        builder.Services.AddSingleton(sp => new AdminAccess(options.AdminKey, sp.GetRequiredService<AccountStore>(), clock));
        }
        builder.Services.AddSingleton(_ => new ProviderSettings(options, clock));
        builder.Services.AddSingleton(_ => new HttpClient(upstream ?? new SocketsHttpHandler
            { AllowAutoRedirect = false, UseCookies = false }, true) { Timeout = Timeout.InfiniteTimeSpan });
        builder.Services.AddSingleton(sp => new ProviderModels(sp.GetRequiredService<HttpClient>()));
        builder.Services.AddSingleton(sp => new GatewayEngine(sp.GetRequiredService<HttpClient>(), options, shared is null ? sp.GetRequiredService<TokenLedger>() : null, sp.GetRequiredService<ProviderSettings>(), sp.GetRequiredService<ProviderModels>(), shared));
        var app = builder.Build();
        if (shared is not null) app.Lifetime.ApplicationStopped.Register(shared.Dispose);
        // Only trust the immediate loopback reverse proxy. Nginx replaces both
        // headers; public clients cannot claim loopback identity or HTTP origin.
        app.UseForwardedHeaders(new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
        {
            ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1,
            RequireHeaderSymmetry = true
        });
        // Fail closed on a corrupt/locked ledger at startup, rather than first request.
        if (shared is null)
        {
        _ = app.Services.GetRequiredService<TokenLedger>();
        _ = app.Services.GetRequiredService<ProviderSettings>();
        _ = app.Services.GetRequiredService<AccountStore>();
        _ = app.Services.GetRequiredService<ApiKeyStore>();
        }
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            try { await next(context); }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (context.Response.HasStarted) { context.Abort(); return; }
                var failure = error as GatewayFailure;
                context.Response.StatusCode = failure?.Status ?? (error is ArgumentException or JsonException or BadHttpRequestException ? 400 : 503);
                await context.Response.WriteAsJsonAsync(new GatewayError(failure?.Code ?? "request_failed",
                    failure?.Message ?? "请求无法完成，未返回可执行计划。"), JsonData.Options, context.RequestAborted);
            }
        });
        if (shared is null) app.Use(app.Services.GetRequiredService<AdminAccess>().Authorize);
        app.Use(async (context, next) =>
        {
            if (context.Request.Path == "/v1/login" || context.Request.Path.StartsWithSegments("/v1/recovery") || context.Request.Path.StartsWithSegments("/auth") || context.Request.Path.StartsWithSegments("/client") || context.Request.Path.StartsWithSegments("/v1/browser-login"))
            {
                context.Response.Headers["Referrer-Policy"] = "no-referrer";
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["X-Frame-Options"] = "DENY";
                var limit = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if (limit is not null) limit.MaxRequestBodySize = 4096;
                if (!context.Request.IsHttps && (context.Connection.RemoteIpAddress is not { } address || !System.Net.IPAddress.IsLoopback(address)))
                    throw new GatewayFailure(403, "login_transport", "账号登录需要HTTPS或本机SSH隧道。");
                if (!context.Request.IsHttps && !(context.Request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                    System.Net.IPAddress.TryParse(context.Request.Host.Host, out var host) && System.Net.IPAddress.IsLoopback(host)))
                    throw new GatewayFailure(403, "login_host", "本机登录地址无效。");
                if (context.Request.Headers.ContainsKey("Origin") && context.Request.Headers.Origin != $"{context.Request.Scheme}://{context.Request.Host}")
                    throw new GatewayFailure(403, "login_origin", "拒绝跨站登录请求。");
                if ((context.Request.Path.StartsWithSegments("/auth") || context.Request.Path.StartsWithSegments("/client")) && context.Request.Method != "GET" && context.Request.Headers.Origin != $"{context.Request.Scheme}://{context.Request.Host}")
                    throw new GatewayFailure(403, "login_origin", "拒绝跨站登录请求。");
            }
            await next(context);
        });
        if (shared is null)
        {
        AdminSite.Map(app);
        BrowserLoginSite.Map(app);
        }
        app.MapGet("/health", (ProviderSettings provider) => new { status = "ok", platform = "macos", identity_mode = shared is null ? "independent" : "shared", provider_configured = provider.Snapshot() is var snapshot && snapshot.Connection("light").Key is not null && snapshot.Connection("pro").Key is not null });
        if (shared is null)
        {
        app.MapPost("/admin/tokens", (IssueTokenRequest request, TokenLedger ledger) => Results.Json(ledger.Issue(request), JsonData.Options));
        app.MapGet("/admin/tokens", (TokenLedger ledger) => Results.Json(ledger.List(), JsonData.Options));
        app.MapPut("/admin/tokens/{id}", (string id, QuotaUpdate request, TokenLedger ledger) => Results.Json(ledger.UpdateLimit(id, request.TokenLimit), JsonData.Options));
        app.MapDelete("/admin/tokens/{id}", (string id, TokenLedger ledger) => { ledger.Revoke(id); return Results.NoContent(); });
        app.MapPost("/v1/login", (HttpContext context, AccountLoginRequest request, AccountStore accounts) =>
            Results.Json(accounts.Login(request, context.Connection.RemoteIpAddress?.ToString() ?? "unknown"), JsonData.Options));
        app.MapPost("/v1/logout", (HttpContext context, AccountStore accounts) => { accounts.Logout(Bearer(context)); return Results.NoContent(); });
        app.MapPost("/v1/recovery/verify-password", (HttpContext context, RecoveryPasswordRequest request, AccountStore accounts) =>
        { accounts.VerifyRecoveryPassword(Bearer(context), request.Password, context.Connection.RemoteIpAddress?.ToString() ?? "unknown"); return Results.NoContent(); });
        app.MapGet("/v1/token", (HttpContext context, TokenLedger ledger, GatewayCredentials credentials) => Results.Json(ledger.Inspect(credentials.Resolve(Bearer(context))), JsonData.Options));
        app.MapGet("/v1/token-reminder", (HttpContext context, TokenLedger ledger, GatewayCredentials credentials) =>
        {
            var quota = ledger.Inspect(credentials.Resolve(Bearer(context)));
            return Results.Json(new TokenReminderSnapshot(quota, quota.ReminderThreshold), JsonData.Options);
        });
        }
        else app.Use((context, next) => shared.Proxy(context, next, app.Services.GetRequiredService<ProviderSettings>(), options.AdminKey));
        app.MapPost("/v1/plan", async (HttpContext context, GatewayRequest request, GatewayEngine engine) =>
        {
            var access = shared is null ? app.Services.GetRequiredService<GatewayCredentials>().Resolve(Bearer(context)) : await shared.ResolveAsync(Bearer(context), context.RequestAborted);
            GatewayValidation.Request(request);
            if (context.Request.GetTypedHeaders().Accept?.Any(value => value.MediaType == GatewayStreaming.MediaType) != true)
                return Results.Json(await engine.PlanAsync(access, request, context.RequestAborted), JsonData.Options);
            context.Response.ContentType = GatewayStreaming.MediaType;
            context.Response.Headers["X-Accel-Buffering"] = "no";
            context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();
            async Task WriteAsync(GatewayStreamEvent item)
            {
                await context.Response.WriteAsync(JsonSerializer.Serialize(item, GatewayStreaming.Options) + "\n", context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
            }
            try
            {
                await WriteAsync(new("progress", "connecting"));
                var reply = await engine.PlanAsync(access, request, context.RequestAborted,
                    activity => WriteAsync(new("progress", activity)));
                await WriteAsync(new("result", Reply: reply));
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (Exception error)
            {
                var failure = error as GatewayFailure;
                await WriteAsync(new("error", Error: new(failure?.Code ?? "request_failed", "请求未完成。")));
            }
            return Results.Empty;
        });
        return app;
    }
    private static string Bearer(HttpContext context)
    {
        var value = context.Request.Headers.Authorization.ToString();
        return value.StartsWith("Bearer ", StringComparison.Ordinal) && value.Length <= 512 ? value[7..] : "";
    }
}
