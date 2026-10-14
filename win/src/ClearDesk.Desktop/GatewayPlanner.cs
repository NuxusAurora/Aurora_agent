using System.IO;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Owns only semantic planning. The UI reports actual execution via the existing IPlanner contract.
public sealed class GatewayPlanner : IPlanner
{
    private readonly GatewayClient _client;
    private readonly Func<AgentVariant> _variant;
    private readonly PlannerConversation _conversation;
    private readonly UserMemoryStore _memory;
    private readonly SoulStore _soul;
    private readonly Func<string>? _icons;
    private readonly Func<string>? _looks;
    private readonly Func<string[]>? _dockIds;
    private readonly TimeSpan _timeout;
    private readonly ILocalToolRuntime? _tools;
    private readonly TaskJournal _tasks;
    private string? _activeRequest;
    private string? _stopReason;
    private bool _reportEnabled;
    private bool _goalComplete;
    private string _runId = "";
    private string _submittedRequest = "";
    private string _checkpointWarning = "";
    private readonly List<string> _toolOutcomes = [];
    public string ToolExecutionSummary => string.Join("\n", _toolOutcomes);
    public GatewayPlanner(GatewayClient client, string dataRoot, Func<AgentVariant> variant,
        Func<string>? icons = null, Func<string>? looks = null, Func<string[]>? dockIds = null, TimeSpan? timeout = null, ILocalToolRuntime? tools = null)
    {
        _client = client; _variant = variant; _icons = icons; _looks = looks; _dockIds = dockIds;
        _conversation = new(Path.Combine(dataRoot, "gateway-context"));
        _memory = new(dataRoot);
        _soul = new(dataRoot);
        _tools = tools;
        _tasks = new(dataRoot);
        _timeout = timeout ?? (tools is null ? TimeSpan.FromSeconds(105) : TimeSpan.FromMinutes(45));
    }
    public string ConversationWarning => string.Join("\n", new[] { _conversation.Warning, _memory.Warning, _soul.Warning, _tasks.Warning, _checkpointWarning }.Where(value => value.Length != 0));
    public string TaskStatus => _tasks.Describe() + ((_tools as INativeLocalToolRuntime)?.WorkContext is { Length: > 0 } context ? "\n" + context : "");
    public bool CanSteerWork => _variant() == AgentVariant.Pro && (_tools as INativeLocalToolRuntime)?.WorkContext.Length > 0 && _tasks.Current?.Status is not ("completed" or "cancelled");
    public void PauseTask() { _stopReason = "paused"; _tasks.Set("paused", "任务已暂停，已完成的外部操作可能保留。"); (_tools as INativeLocalToolRuntime)?.SetWorkStatus("paused"); }
    public void CancelTask() { _stopReason = "cancelled"; _tasks.Set("cancelled", "任务已取消，不自动回滚已完成的外部操作。"); (_tools as INativeLocalToolRuntime)?.SetWorkStatus("cancelled"); }
    public void PrepareExecution(string request) { if (_reportEnabled && request == _submittedRequest) _tasks.Set("executing", "组件计划开始执行，实际结果尚未确认。"); }
    public void ReportExecution(string request, bool success, string outcome)
    {
        if (!_reportEnabled || request != _submittedRequest) return;
        _conversation.RecordOutcome(_activeRequest ?? request, outcome);
        if (success && _goalComplete) (_tools as INativeLocalToolRuntime)?.RequireWorkCompletion();
        (_tools as INativeLocalToolRuntime)?.SetWorkStatus(success && _goalComplete ? "completed" : "paused");
        _tasks.Set(success && _goalComplete ? "completed" : "paused", outcome);
        _reportEnabled = false;
    }
    public void RecordOutcome(string request, string outcome)
    {
        if (request != _submittedRequest) return;
        _conversation.RecordOutcome(_activeRequest ?? request, outcome);
        if (_reportEnabled && _tasks.Current?.Status is "running" or "ready" or "executing")
        { try { _tasks.Set("interrupted", outcome); } catch (IOException error) { _checkpointWarning = error.Message; } }
    }
    public void ResetConversation() => _conversation.Clear();
    public async Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        _toolOutcomes.Clear();
        _reportEnabled = false;
        if (request.Trim() is "开始新对话" or "新对话") { _conversation.StartNew(); return new("新对话已开始。", []); }
        if (request.Trim() is "任务状态" or "查看任务") return new(TaskStatus, []);
        if (request.Trim() is "取消任务") { CancelTask(); return new("任务已取消；已完成的外部操作可能保留。", []); }
        if (request.Trim() is "暂停" or "暂停任务") { PauseTask(); return new(TaskStatus, []); }
        var memory = _memory.Snapshot(); var soul = _soul.Snapshot();
        _submittedRequest = request;
        var checkpoint = request.Trim() is "继续任务" or "继续上次任务" or "恢复任务" ? _tasks.Resume() :
            request.StartsWith("补充任务：", StringComparison.Ordinal) ? _tasks.ContinueWith(request["补充任务：".Length..]) : _tasks.Start(request);
        request = checkpoint.Request; _activeRequest = request; _stopReason = null; _reportEnabled = true; _goalComplete = false; _runId = Guid.NewGuid().ToString("N")[..8];
        var variant = _variant();
        if (variant != AgentVariant.Pro && (_tools as INativeLocalToolRuntime)?.IsWorkTask(checkpoint.Id) == true)
            throw new InvalidOperationException("请切换Aurora-pro继续工作任务。");
        if (_tools is INativeLocalToolRuntime workRuntime) workRuntime.BindWork(checkpoint.Id, request, variant == AgentVariant.Pro, _runId);
        foreach (var step in checkpoint.Steps.Where(step => step.State == "success"))
        {
            var summary = ToolOutcomeSummary.Describe(step.Call, new(step.Call.Id, true, step.Output));
            if (summary.Length != 0) _toolOutcomes.Add(summary);
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(_timeout);
        // Capture the persisted product choice at request start, never consult WPF controls.
        var input = new GatewayRequest(request, variant == AgentVariant.Pro ? "pro" : "light", state.Copy(), screen,
            _conversation.Describe(), _icons?.Invoke() ?? "没有活动设置；默认right/normal。",
            _looks?.Invoke() ?? "底栏和模板未接入。", _dockIds?.Invoke() ?? DockSettings.AllowedItems, _tools is not null,
            NativeToolsAvailable: _tools is INativeLocalToolRuntime,
            DesktopCreationAvailable: _tools is INativeLocalToolRuntime { DesktopCreationAvailable: true },
            DesktopOrganizationAvailable: _tools is INativeLocalToolRuntime { DesktopOrganizationAvailable: true },
            TaskExecutionAvailable: true,
            BrowserToolsAvailable: _tools is INativeLocalToolRuntime { BrowserToolsAvailable: true },
            VisualToolsAvailable: _tools is INativeLocalToolRuntime { VisualToolsAvailable: true },
            UserMemoryAvailable: true, UserMemory: memory, Soul: soul,
            WorkToolsAvailable: variant == AgentVariant.Pro && _tools is INativeLocalToolRuntime { WorkToolsAvailable: true });
        GatewayValidation.Request(input);
        await using var toolScope = _tools is INativeLocalToolRuntime native ? await native.OpenRequestAsync(timeout.Token) : null;
        if (_tools is INativeLocalToolRuntime restoredRuntime) restoredRuntime.RestoreVerification(checkpoint.Verification);
        _conversation.Begin(request);
        try
        {
            var history = new List<LocalToolTurn>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            GatewayReply result;
            while (true)
            {
                timeout.Token.ThrowIfCancellationRequested();
                var context = _conversation.Describe();
                var taskContext = _tasks.Context();
                context += "\n" + taskContext;
                if (input.WorkToolsAvailable) context += "\n" + ((_tools as INativeLocalToolRuntime)?.WorkContext ?? "");
                result = await _client.PlanAsync(input with { Conversation = context, LookConfiguration = _looks?.Invoke() ?? input.LookConfiguration,
                    DockItemIds = _dockIds?.Invoke() ?? input.DockItemIds, ToolHistory = history.Count == 0 ? null : [.. history] }, timeout.Token);
                if (_tools is INativeLocalToolRuntime modelRuntime) modelRuntime.ModelTurnCompleted();
                if (result.ToolCalls is not { Length: > 0 } calls) break;
                if (_tools is null || history.Any(turn => turn.Results.Any(value => !value.Success)))
                    throw new InvalidOperationException("AI工具回路未完成，剩余计划未执行。已完成的系统操作可能保留。");
                LocalTools.ValidateCalls(calls);
                if (calls.Any(call => !ids.Add(call.Id))) throw new InvalidDataException("AI重复返回已执行的工具身份，未重放操作。");
                var outputs = new List<LocalToolResult>();
                foreach (var call in calls)
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    // Once a tool fails, do not execute the rest of the batch or
                    // let a later model response route around an approval denial.
                    var output = outputs.Any(value => !value.Success)
                        ? new LocalToolResult(call.Id, false, "前一个工具失败，本工具未执行。")
                        : await ExecuteTrackedAsync(request, call, timeout.Token);
                    if (output.Id != call.Id) throw new InvalidDataException("本机工具返回了不匹配的身份。");
                    outputs.Add(output);
                }
                history.Add(new(calls, [.. outputs], result.ProviderContinuation));
                LocalTools.ValidateHistory([.. history]);
            }
            var failedTool = history.SelectMany(turn => turn.Results).FirstOrDefault(value => !value.Success);
            if (failedTool is not null)
                throw new InvalidOperationException(failedTool.Output + "\n剩余计划未执行；已完成的系统操作可能保留。");
            if (_tools is INativeLocalToolRuntime { PendingVerification.Length: > 0 } unverified)
                throw new InvalidOperationException("操作后验证尚未完成：" + unverified.PendingVerification + "。进度已保留，请继续任务进行读回验证。");
            if (_tasks.Current?.NeedsObservation == true && (result.TaskComplete == true || result.Plan.Actions.Length != 0))
                throw new InvalidOperationException("中断操作尚未重新观测，不能执行修改或报告任务完成。请继续任务先读回实际状态。");
            timeout.Token.ThrowIfCancellationRequested();
            _memory.Apply(request, result.MemoryChanges);
            _goalComplete = result.TaskComplete == true;
            if (_goalComplete && input.WorkToolsAvailable) (_tools as INativeLocalToolRuntime)?.RequireWorkCompletion();
            _tasks.Set("ready", _goalComplete ? "目标已规划完成，等待真实执行报告。" : "目标尚未完成，等待补充或继续。", "");
            _conversation.Remember(request, result.Plan);
            return result.Plan;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            const string message = "AI网关请求超时，剩余计划未执行；已完成的系统操作可能保留，上游可能已有用量。";
            _tasks.Set("interrupted", message); _conversation.RememberFailure(request, message + " 可以说「继续任务」。"); throw new TimeoutException(message + " 可以说「继续任务」。");
        }
        catch (OperationCanceledException)
        { _tasks.Set(_stopReason ?? "interrupted", "任务已停止，已完成的外部操作可能保留；中断的操作需重新观测。"); _conversation.RememberFailure(request, "请求已停止，进度已保留，不能假定已完成的系统操作回滚。"); throw; }
        catch (Exception)
        { if (_tasks.Current?.Status is not ("cancelled" or "paused")) _tasks.Set("interrupted", "执行中断，进度已保留；先观测实际状态再继续。"); _conversation.RememberFailure(request, "网关请求失败，剩余计划未执行；已完成的系统操作可能保留。"); throw; }
    }
    private async Task<LocalToolResult> ExecuteTrackedAsync(string request, LocalToolCall call, CancellationToken cancellation)
    {
        var observation = _tasks.IsFreshObservation(call, (_tools as INativeLocalToolRuntime)?.WorkspaceRoot ?? "");
        var uncertainOffice = _tasks.Current?.Steps.LastOrDefault(step => step.State == "unconfirmed" && step.Call.Name is "create_office" or "edit_office" or "export_artifact");
        if (observation && uncertainOffice is not null) observation = (_tools as INativeLocalToolRuntime)?.IsWorkObservation(
            uncertainOffice.Call.Name, uncertainOffice.Call.Id, uncertainOffice.Call.Instruction, call.Name, call.Instruction) == true;
        if (_tasks.Current?.NeedsObservation == true && !observation && call.Name is not ("task_progress" or "list_artifacts"))
            throw new InvalidOperationException("中断后必须先重新观测目标状态，未重放或执行修改。");
        _tasks.Before(call with { Id = _runId + "_" + call.Id }); // Persistence failure prevents tool execution.
        var arguments = call.Name == "task_progress" ? NativeToolCatalog.Arguments(call) : default;
        var result = call.Name == "task_progress" ? new LocalToolResult(call.Id, true, _tasks.ReadSteps(arguments.GetProperty("start_index").GetInt32(), arguments.GetProperty("count").GetInt32())) : await _tools!.ExecuteAsync(request, call, cancellation);
        if (result.Id != call.Id) throw new InvalidDataException("本机工具返回了不匹配的身份。");
        var summary = ToolOutcomeSummary.Describe(call, result);
        if (summary.Length != 0) _toolOutcomes.Add(summary);
        _tasks.After(result with { Id = _runId + "_" + result.Id }, (_tools as INativeLocalToolRuntime)?.PendingVerification ?? "");
        if (result.Success && observation) _tasks.Observed();
        return result;
    }
}
