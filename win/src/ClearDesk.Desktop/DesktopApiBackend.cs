using System.Collections.Concurrent;
using System.Text.Json;
using System.Windows.Threading;
using Aurora.ControlApi;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal sealed record ApiUiOperation(ApiOperation Definition,
    Func<ApiRequest, ApiExecutionContext, CancellationToken, Task<object?>> Execute,
    Func<ApiTarget?, string?>? Unavailable = null);

internal sealed class ApiToolSession(string id, ApiTarget target, NativeToolRuntime runtime,
    IAsyncDisposable requestScope, Func<Task> cleanup) : IAsyncDisposable
{
    internal string Id { get; } = id;
    internal ApiTarget Target { get; } = target;
    internal NativeToolRuntime Runtime { get; } = runtime;
    internal SemaphoreSlim Gate { get; } = new(1);
    internal CancellationTokenSource Closing { get; } = new();
    internal ApiExecutionContext? Context;
    private long _lastUsed = DateTimeOffset.UtcNow.UtcTicks;
    internal DateTimeOffset LastUsed { get => new(Interlocked.Read(ref _lastUsed), TimeSpan.Zero); set => Interlocked.Exchange(ref _lastUsed, value.UtcTicks); }
    private int _disposed;
    internal static async Task<ApiToolSession> OpenAsync(string id, ApiTarget target,
        Func<Func<ToolApproval, CancellationToken, Task<bool>>, NativeToolRuntime> create,
        Func<ToolApproval, CancellationToken, Task<bool>> approve, Func<Task> cleanup, CancellationToken cancellation)
    {
        ApiToolSession? session = null;
        async Task<bool> Prompt(ToolApproval operation, CancellationToken token)
        {
            session?.Context?.AwaitingUser();
            try { return await approve(operation, token); }
            finally { session?.Context?.Report("已收到审批决定"); }
        }
        NativeToolRuntime? runtime = null;
        try
        {
            runtime = create(Prompt);
            var requestScope = await runtime.OpenRequestAsync(cancellation);
            return session = new(id, target, runtime, requestScope, cleanup);
        }
        catch { try { runtime?.Dispose(); } finally { await cleanup(); } throw; }
    }
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Closing.Cancel(); await Gate.WaitAsync();
        try
        {
            try { await requestScope.DisposeAsync(); }
            finally { try { Runtime.Dispose(); } finally { await cleanup(); } }
        }
        finally { Gate.Release(); Closing.Dispose(); }
    }
}

// Only the composition layer knows WPF and actual runtime capabilities.
internal sealed class DesktopApiBackend(Dispatcher dispatcher, Dictionary<string, ApiUiOperation> ui,
    Func<ApiTarget, string, CancellationToken, Task<ApiToolSession>> createSession) : IControlApiBackend, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, ApiToolSession> _sessions = new();
    private readonly SemaphoreSlim _registration = new(1);
    private readonly CancellationTokenSource _closing = new();
    private Task? _expiry;
    internal static readonly JsonElement EmptySchema = ApiJson.Schema(new { type = "object", additionalProperties = false, properties = new { } });
    internal static JsonElement Shape(params (string Name, object Schema, bool Required)[] fields) => ApiJson.Schema(new
    {
        type = "object", additionalProperties = false,
        properties = fields.ToDictionary(field => field.Name, field => field.Schema),
        required = fields.Where(field => field.Required).Select(field => field.Name).ToArray()
    });
    internal static object Text(int? maximum = null) => maximum is { } max ? new { type = "string", maxLength = max } : new { type = "string" };
    private static JsonElement[] NativeDefinitions => NativeToolCatalog.DefinitionsFor(true, browser: true, visual: true,
        task: false, organization: true, work: false, largeFiles: true).Select(ApiJson.Schema).ToArray();
    public Task<IReadOnlyList<ApiOperation>> DescribeAsync(ApiTarget? target, CancellationToken cancellation)
        => dispatcher.InvokeAsync<IReadOnlyList<ApiOperation>>(() =>
        {
            cancellation.ThrowIfCancellationRequested();
            var list = ui.Values.Select(item => { var reason=item.Unavailable?.Invoke(target); return item.Definition with { Available=reason is null, Reason=reason }; }).ToList();
            var openReason = target is not { Mode: "light", ConversationId: null } ? "需要明确 Light 目标。" :
                target.ToolSessionId is not null ? "新上下文不能携带旧 tool_session_id。" : null;
            list.Add(new("tools.session.open", "建立独立工具上下文", EmptySchema, Available: openReason is null, Reason: openReason));
            list.Add(new("tools.session.close", "结束指定工具上下文", EmptySchema, Available: HasSession(target), Reason: HasSession(target) ? null : "需要有效工具上下文。"));
            list.Add(new ApiOperation("tools.session.list", "查询本实例工具上下文", EmptySchema) { MayChangeState = false });
            var session = target?.ToolSessionId is { } id && _sessions.TryGetValue(id, out var found) && Matches(found, target) ? found : null;
            foreach (var definition in NativeDefinitions)
            {
                var function = definition.GetProperty("function"); var name = function.GetProperty("name").GetString()!;
                var role = target is { Mode: "light", ConversationId: null } && AgentRolePolicy.AllowsTool("light", name);
                var available = session is not null && role && !NativeToolCatalog.IsTask(name) &&
                    !NativeToolCatalog.IsWork(name) &&
                    (!NativeToolCatalog.IsBrowser(name) || session.Runtime.BrowserToolsAvailable) &&
                    (!NativeToolCatalog.IsVisual(name) || session.Runtime.VisualToolsAvailable) &&
                    (!NativeToolCatalog.IsOrganization(name) || target!.Mode == "light") &&
                    (!NativeToolCatalog.DesktopCreationTools.Contains(name) || session.Runtime.DesktopCreationAvailable);
                list.Add(new ApiOperation("tools." + name, function.GetProperty("description").GetString()!, function.GetProperty("parameters").Clone(),
                    Interaction: "approval_if_required", Available: available, Reason: available ? null : session is null ? "先调用 tools.session.open 并指定返回的 tool_session_id。" : "当前模式或执行环境未启用此能力。")
                { OutputSchema = ApiJson.Schema(new { type="object",required=new[]{"success","output","artifact","image"},properties=new{
                    success=new{type="boolean"},output=new{type="string"},artifact=new{type=new[]{"string","null"}},image=new{type=new[]{"object","null"}}} }) });
            }
            return list;
        }).Task;
    private bool HasSession(ApiTarget? target) => target?.ToolSessionId is { } id && _sessions.TryGetValue(id, out var session) && Matches(session, target);
    private static bool Matches(ApiToolSession session, ApiTarget target) => session.Target.Mode == target.Mode && session.Target.ConversationId == target.ConversationId;
    private ApiToolSession Session(ApiTarget? target)
        => target?.ToolSessionId is { } id && _sessions.TryGetValue(id, out var session) && Matches(session, target)
            ? session : throw new ApiException("invalid_target", "工具上下文不存在或不属于此目标。", 404);
    public async Task<object?> ExecuteAsync(ApiRequest request, ApiExecutionContext context, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested(); _closing.Token.ThrowIfCancellationRequested();
        if (request.Target is not null && request.Target is not { Mode: "light", ConversationId: null })
            throw new ApiException("invalid_target", "当前客户端仅支持 Light。");
        if (request.Operation == "tools.session.open")
        {
            await _registration.WaitAsync(cancellation);
            try
            {
                if (_sessions.Count >= 32) throw new ApiException("capacity", "工具上下文已满，请先关闭不再使用的上下文。", 429);
                var target = request.Target ?? throw new ApiException("invalid_target", "需要明确目标。");
                if (target.ToolSessionId is not null) throw new ApiException("invalid_target", "新上下文不能携带旧 tool_session_id。");
                var session = await createSession(target, Guid.NewGuid().ToString("N"), cancellation);
                if (cancellation.IsCancellationRequested || _closing.IsCancellationRequested) { await session.DisposeAsync(); cancellation.ThrowIfCancellationRequested(); throw new OperationCanceledException(); }
                _sessions[session.Id] = session; _expiry ??= ExpireAsync();
                return new { tool_session_id = session.Id, mode = target.Mode, conversation_id = target.ConversationId, workspace = session.Runtime.Workspace };
            }
            finally { _registration.Release(); }
        }
        if (request.Operation == "tools.session.list")
            return _sessions.Values.Select(s => new { tool_session_id = s.Id, s.Target.Mode, conversation_id = s.Target.ConversationId, last_used = s.LastUsed }).ToArray();
        if (request.Operation == "tools.session.close")
        {
            var scope = Session(request.Target);
            if (_sessions.TryRemove(scope.Id, out _)) await scope.DisposeAsync();
            return new { status = "closed", tool_session_id = scope.Id };
        }
        if (request.Operation.StartsWith("tools.", StringComparison.Ordinal))
        {
            var scope = Session(request.Target); var name = request.Operation["tools.".Length..];
            if (!AgentRolePolicy.AllowsTool(scope.Target.Mode, name) || NativeToolCatalog.IsTask(name)) throw new ApiException("unavailable", "此模式没有该工具。", 409);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, scope.Closing.Token);
            await scope.Gate.WaitAsync(linked.Token);
            try
            {
                scope.LastUsed = DateTimeOffset.UtcNow; scope.Context = context;
                var result = await scope.Runtime.ExecuteAsync(GatewayPlanner.ExternalRequestPrefix + " " + request.Operation,
                    new(Guid.NewGuid().ToString("N"), name, request.Arguments.GetRawText()), linked.Token);
                if (!result.Success) throw new ApiException(result.FailureKind ?? "execution_failed", result.Output);
                string? artifact = result.Image is { } image ? context.PublishArtifact(image.MediaType, Convert.FromBase64String(image.Base64)) : null;
                return new { result.Success, result.Output, artifact, image = result.Image is { } info ? new { info.MediaType, info.Width, info.Height } : null };
            }
            finally { scope.Context = null; scope.LastUsed = DateTimeOffset.UtcNow; scope.Gate.Release(); }
        }
        if (!ui.TryGetValue(request.Operation, out var operation)) throw new ApiException("unknown_operation", "操作不存在。", 404);
        return await dispatcher.InvokeAsync(() => operation.Execute(request, context, cancellation)).Task.Unwrap();
    }
    private async Task ExpireAsync()
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
            while (await timer.WaitForNextTickAsync(_closing.Token))
                foreach (var session in _sessions.Values)
                {
                    if (!await session.Gate.WaitAsync(0, _closing.Token)) continue;
                    var expired = false;
                    try
                    {
                        if (DateTimeOffset.UtcNow - session.LastUsed > TimeSpan.FromMinutes(10) && _sessions.TryRemove(session.Id, out _))
                        { session.Closing.Cancel(); expired = true; }
                    }
                    finally { session.Gate.Release(); }
                    if (expired)
                    {
                        try { await session.DisposeAsync(); }
                        catch { /* Scope disposal already releases runtime resources in finally; keep expiring other idle scopes. */ }
                    }
                }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested) { }
    }
    public async ValueTask DisposeAsync()
    {
        _closing.Cancel();
        var errors = new List<Exception>();
        try
        {
            try { if (_expiry is not null) await _expiry; } catch (Exception error) { errors.Add(error); }
            foreach (var id in _sessions.Keys)
                if (_sessions.TryRemove(id, out var session))
                    try { await session.DisposeAsync(); } catch (Exception error) { errors.Add(error); }
        }
        finally { _closing.Dispose(); _registration.Dispose(); }
        if (errors.Count > 0) throw new AggregateException("工具上下文清理未全部完成。", errors);
    }
}
