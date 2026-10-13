using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.AspNetCore.Http.Features;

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
        builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("AURORA_GATEWAY_URLS") ?? "http://127.0.0.1:5284");
        builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = 262144);
        builder.Services.ConfigureHttpJsonOptions(json =>
        {
            json.SerializerOptions.PropertyNamingPolicy = JsonData.Options.PropertyNamingPolicy;
            json.SerializerOptions.UnmappedMemberHandling = JsonData.Options.UnmappedMemberHandling;
            json.SerializerOptions.PropertyNameCaseInsensitive = false;
        });
        builder.Services.AddSingleton(_ => new TokenLedger(options.DataDirectory, clock));
        builder.Services.AddSingleton(_ => new HttpClient(upstream ?? new SocketsHttpHandler
            { AllowAutoRedirect = false, UseCookies = false }, true) { Timeout = Timeout.InfiniteTimeSpan });
        builder.Services.AddSingleton(sp => new GatewayEngine(sp.GetRequiredService<HttpClient>(), options, sp.GetRequiredService<TokenLedger>()));
        var app = builder.Build();
        // Fail closed on a corrupt/locked ledger at startup, rather than first request.
        _ = app.Services.GetRequiredService<TokenLedger>();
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
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/admin"))
            {
                var remote = context.Connection.RemoteIpAddress;
                if (remote is null || !IPAddress.IsLoopback(remote) || !SecretEquals(Bearer(context), options.AdminKey))
                    throw new GatewayFailure(401, "admin_unauthorized", "管理接口仅允许本机使用独立管理密钥。");
                context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = 4096;
            }
            await next(context);
        });
        app.MapGet("/health", () => new { status = "ok", provider_configured = !string.IsNullOrWhiteSpace(options.DeepSeekKey) });
        app.MapPost("/admin/tokens", (IssueTokenRequest request, TokenLedger ledger) => Results.Json(ledger.Issue(request), JsonData.Options));
        app.MapGet("/admin/tokens", (TokenLedger ledger) => Results.Json(ledger.List(), JsonData.Options));
        app.MapDelete("/admin/tokens/{id}", (string id, TokenLedger ledger) => { ledger.Revoke(id); return Results.NoContent(); });
        app.MapGet("/v1/token", (HttpContext context, TokenLedger ledger) => Results.Json(ledger.Inspect(Bearer(context)), JsonData.Options));
        app.MapPost("/v1/plan", async (HttpContext context, GatewayRequest request, GatewayEngine engine) =>
            Results.Json(await engine.PlanAsync(Bearer(context), request, context.RequestAborted), JsonData.Options));
        return app;
    }
    private static string Bearer(HttpContext context)
    {
        var value = context.Request.Headers.Authorization.ToString();
        return value.StartsWith("Bearer ", StringComparison.Ordinal) && value.Length <= 512 ? value[7..] : "";
    }
    private static bool SecretEquals(string supplied, string expected) => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(supplied)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
