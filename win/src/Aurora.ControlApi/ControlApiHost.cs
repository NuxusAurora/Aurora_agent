using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurora.ControlApi;

public sealed class ControlApiHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ApiJobs _jobs;
    private readonly CancellationTokenSource _closing = new();
    private int _disposed;
    public string Endpoint { get; private set; }
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public string InstanceId { get; } = Guid.NewGuid().ToString("N");
    private ControlApiHost(WebApplication app, ApiJobs jobs) { _app = app; _jobs = jobs; Endpoint = ""; }
    public static async Task<ControlApiHost> StartAsync(IControlApiBackend backend, CancellationToken cancellation = default, string? clientVersion = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        builder.Services.ConfigureHttpJsonOptions(options =>
        { options.SerializerOptions.PropertyNamingPolicy = ApiJson.Options.PropertyNamingPolicy; });
        var app = builder.Build(); var jobs = new ApiJobs(backend);
        var host = new ControlApiHost(app, jobs);
        app.Use(async (http, next) =>
        {
            try
            {
                if (!IPAddress.IsLoopback(http.Connection.RemoteIpAddress ?? IPAddress.None) ||
                    http.Request.Host.Host != "127.0.0.1" || http.Request.Host.Port != http.Connection.LocalPort ||
                    http.Request.Headers.ContainsKey("Origin"))
                    throw new ApiException("forbidden", "仅接受本机程序请求。", 403);
                var auth = http.Request.Headers.Authorization;
                var expected = Encoding.ASCII.GetBytes("Bearer " + host.Token);
                if (auth.Count != 1 || auth[0] is not { } actual ||
                    !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(actual), expected))
                    throw new ApiException("unauthorized", "需要本机 API 访问令牌。", 401);
                if (host._closing.IsCancellationRequested) throw new ApiException("stopping", "API 正在关闭。", 503);
                await next(http);
            }
            catch (Exception error) when (!http.Response.HasStarted)
            {
                var failure = error as ApiException ?? (error is JsonException or InvalidDataException or BadHttpRequestException
                    ? new("invalid_input", "请求格式无效。") : new ApiException("request_failed", "请求未完成。", 500));
                http.Response.StatusCode = failure.Status;
                await http.Response.WriteAsJsonAsync(new { error = new { code = failure.Code, message = failure.Message } }, http.RequestAborted);
            }
        });
        app.MapGet("/v1/info", () => new { api_version = "1", instance_id = host.InstanceId, client_version = clientVersion, ready = true });
        app.MapGet("/v1/capabilities", (Delegate)(async (HttpContext http) =>
            Results.Json(await backend.DescribeAsync(Target(http), http.RequestAborted), ApiJson.Options)));
        app.MapGet("/v1/openapi.json", async (HttpContext http) =>
        {
            var operations = await backend.DescribeAsync(Target(http), http.RequestAborted);
            return Results.Json(OpenApi(operations), new JsonSerializerOptions { PropertyNamingPolicy = null });
        });
        app.MapPost("/v1/operations", async (HttpContext http) =>
        {
            if (!string.Equals(http.Request.ContentType?.Split(';')[0].Trim(), "application/json", StringComparison.OrdinalIgnoreCase))
                throw new ApiException("content_type", "需要 application/json。", 415);
            using var document = await JsonDocument.ParseAsync(http.Request.Body, new() { MaxDepth = 32 }, http.RequestAborted);
            ApiValidation.NoDuplicates(document.RootElement);
            var request = document.RootElement.Deserialize<ApiRequest>(ApiJson.Options) ?? throw new ApiException("invalid_input", "请求为空。");
            if (request.Operation is not { Length: > 0 and <= 120 } || request.Arguments.ValueKind != JsonValueKind.Object)
                throw new ApiException("invalid_input", "操作名称或参数无效。");
            ValidateTarget(request.Target);
            var keys = http.Request.Headers["Idempotency-Key"];
            if (keys.Count > 1 || keys.Count == 1 && (keys[0] is not { Length: >= 1 and <= 128 } key || key.Any(char.IsControl)))
                throw new ApiException("invalid_input", "幂等键无效。");
            var digest = ApiValidation.Canonical(document.RootElement);
            var existing = jobs.Existing(digest, keys.Count == 0 ? null : keys[0]);
            if (existing is not null) return Results.Json(existing.Snapshot(), ApiJson.Options, statusCode: 202);
            var operation = (await backend.DescribeAsync(request.Target, http.RequestAborted)).SingleOrDefault(item => item.Name == request.Operation)
                ?? throw new ApiException("unknown_operation", "操作未注册。", 404);
            if (!operation.Available) throw new ApiException("unavailable", operation.Reason ?? "当前目标不支持此操作。", 409);
            ApiValidation.Validate(request.Arguments, operation.InputSchema);
            var job = jobs.Submit(request, digest, keys.Count == 0 ? null : keys[0]);
            return Results.Json(job.Snapshot(), ApiJson.Options, statusCode: 202);
        });
        app.MapGet("/v1/jobs/{id}", (string id) => Results.Json(jobs.Get(id).Snapshot(), ApiJson.Options));
        app.MapGet("/v1/jobs/{id}/events", (string id, HttpContext http) =>
        {
            if (!long.TryParse(http.Request.Query["after"].FirstOrDefault() ?? "0", out var after)) throw new ApiException("invalid_cursor", "事件游标无效。");
            return Results.Json(jobs.Get(id).Events(after), ApiJson.Options);
        });
        app.MapPost("/v1/jobs/{id}/cancel", (string id) =>
        { var job = jobs.Get(id); job.CancelRequest(); return Results.Json(job.Snapshot(), ApiJson.Options, statusCode: 202); });
        app.MapDelete("/v1/jobs/{id}", (string id) => { jobs.Release(id); return Results.NoContent(); });
        app.MapGet("/v1/jobs/{id}/artifacts/{artifact}", (string id, string artifact) =>
            jobs.Get(id).Artifacts.TryGetValue(artifact, out var data) ? Results.Bytes(data.Bytes, data.MediaType) : throw new ApiException("not_found", "输出附件不存在。", 404));
        try
        {
            await app.StartAsync(cancellation);
            host.Endpoint = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return host;
        }
        catch { await host.DisposeAsync(); throw; }
    }
    private static ApiTarget? Target(HttpContext http)
    {
        if (http.Request.Query.Keys.Any(key => key is not ("mode" or "conversation_id" or "tool_session_id"))) throw new ApiException("invalid_input", "未知目标字段。");
        if (http.Request.Query.Any(field => field.Value.Count != 1) ||
            http.Request.Query.Count != 0 && !http.Request.Query.ContainsKey("mode")) throw new ApiException("invalid_target", "目标字段需要唯一的 mode。");
        var mode = http.Request.Query["mode"].FirstOrDefault();
        var target = mode is null ? null : new ApiTarget(mode, http.Request.Query["conversation_id"].FirstOrDefault(), http.Request.Query["tool_session_id"].FirstOrDefault());
        ValidateTarget(target); return target;
    }
    private static void ValidateTarget(ApiTarget? target)
    {
        if (target is null) return;
        if (target.Mode is not ("light" or "pro") ||
            target.ConversationId is { } chat && !Guid.TryParseExact(chat, "N", out _) ||
            target.ToolSessionId is { } session && !Guid.TryParseExact(session, "N", out _))
            throw new ApiException("invalid_target", "模式或目标身份无效。");
    }
    private static object OpenApi(IReadOnlyList<ApiOperation> operations) => new
    {
        openapi = "3.1.0", info = new { title = "Aurora Control API", version = "1" },
        components = new { securitySchemes = new { localBearer = new { type = "http", scheme = "bearer" } } },
        security = new[] { new Dictionary<string, string[]> { ["localBearer"] = [] } },
        paths = new Dictionary<string, object>
        {
            ["/v1/operations"] = new { post = new { parameters = new[]{new {name="Idempotency-Key",@in="header",required=false,schema=new{type="string",maxLength=128}}}, requestBody = new { required = true, content = new Dictionary<string, object> {
                ["application/json"] = new { schema = new { oneOf = operations.Select(op => new { type = "object", additionalProperties = false,
                    required = new[]{"operation","arguments"}, properties = new { operation = new { @const=op.Name }, target = op.TargetSchema, arguments=op.InputSchema } }).ToArray() } } } },
                responses = new Dictionary<string, object> { ["202"] = new { description="Accepted; inspect the returned job before reporting completion" } } } },
            ["/v1/info"] = new { get = new { responses = new Dictionary<string, object> { ["200"] = new { description="Instance metadata" } } } },
            ["/v1/capabilities"] = new { get = new { parameters=TargetParameters(),responses = new Dictionary<string, object> { ["200"] = new { description="Operations, input/output/target schemas, potential state changes and actual target availability" } } } },
            ["/v1/jobs/{id}"] = new { get = new { parameters = new[]{new { name="id", @in="path", required=true, schema=new { type="string" } }}, responses = new Dictionary<string, object> { ["200"]=new { description="Observed job state" } } },
                delete = new {parameters=new[]{new{name="id",@in="path",required=true,schema=new{type="string"}}},responses=new Dictionary<string,object>{["204"]=new{description="Terminal job released; its idempotency identity will not be replayed"}}} },
            ["/v1/jobs/{id}/cancel"] = new { post = new { parameters = new[]{new { name="id", @in="path", required=true, schema=new {type="string"}}}, responses = new Dictionary<string, object>{["202"]=new{description="Cancellation requested; inspect real job status"}} } },
            ["/v1/jobs/{id}/events"] = new { get = new { parameters = new object[]{new {name="id",@in="path",required=true,schema=new{type="string"}},new{name="after",@in="query",required=false,schema=new{type="integer",minimum=0}}}, responses = new Dictionary<string,object>{["200"]=new{description="Observed events with cursor"},["410"]=new{description="Cursor expired"}} } },
            ["/v1/jobs/{id}/artifacts/{artifact}"] = new { get = new { parameters = new[]{"id","artifact"}.Select(name=>new{name,@in="path",required=true,schema=new{type="string"}}).ToArray(), responses=new Dictionary<string,object>{["200"]=new{description="Task-owned output bytes"}} } },
            ["/v1/openapi.json"] = new { get = new { parameters=TargetParameters(),responses=new Dictionary<string,object>{["200"]=new{description="This authenticated API contract"}} } }
        }
    };
    private static object[] TargetParameters() => new object[]
    {
        new {name="mode",@in="query",required=false,schema=new{type="string",@enum=new[]{"light","pro"}}},
        new {name="conversation_id",@in="query",required=false,schema=new{type="string",pattern="^[0-9a-fA-F]{32}$"}},
        new {name="tool_session_id",@in="query",required=false,schema=new{type="string",pattern="^[0-9a-fA-F]{32}$"}}
    };
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { RequestStop(); await _jobs.DisposeAsync(); }
        finally
        {
            try { await _app.StopAsync(); }
            finally { await _app.DisposeAsync(); _closing.Dispose(); }
        }
    }
    public void RequestStop() { _closing.Cancel(); _jobs.Cancel(); }
}
