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
    private readonly Func<string>? _icons;
    private readonly Func<string>? _looks;
    private readonly Func<string[]>? _dockIds;
    private readonly TimeSpan _timeout;
    private readonly ILocalToolRuntime? _tools;
    public GatewayPlanner(GatewayClient client, string dataRoot, Func<AgentVariant> variant,
        Func<string>? icons = null, Func<string>? looks = null, Func<string[]>? dockIds = null, TimeSpan? timeout = null, ILocalToolRuntime? tools = null)
    {
        _client = client; _variant = variant; _icons = icons; _looks = looks; _dockIds = dockIds;
        _conversation = new(Path.Combine(dataRoot, "gateway-context"));
        _tools = tools;
        _timeout = timeout ?? (tools is null ? TimeSpan.FromSeconds(105) : TimeSpan.FromMinutes(12));
    }
    public string ConversationWarning => _conversation.Warning;
    public void RecordOutcome(string request, string outcome) => _conversation.RecordOutcome(request, outcome);
    public void ResetConversation() => _conversation.Clear();
    public async Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(_timeout);
        // Capture the persisted product choice at request start, never consult WPF controls.
        var input = new GatewayRequest(request, _variant() == AgentVariant.Pro ? "pro" : "light", state.Copy(), screen,
            _conversation.Describe(), _icons?.Invoke() ?? "没有活动设置；默认right/normal。",
            _looks?.Invoke() ?? "底栏和模板未接入。", _dockIds?.Invoke() ?? DockSettings.AllowedItems, _tools is not null,
            NativeToolsAvailable: _tools is INativeLocalToolRuntime,
            DesktopCreationAvailable: _tools is INativeLocalToolRuntime { DesktopCreationAvailable: true });
        GatewayValidation.Request(input);
        await using var toolScope = _tools is INativeLocalToolRuntime native ? await native.OpenRequestAsync(timeout.Token) : null;
        _conversation.Begin(request);
        try
        {
            var history = new List<LocalToolTurn>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            GatewayReply result;
            while (true)
            {
                result = await _client.PlanAsync(input with { ToolHistory = history.Count == 0 ? null : [.. history] }, timeout.Token);
                if (result.ToolCalls is not { Length: > 0 } calls) break;
                if (_tools is null || history.Count >= LocalTools.MaximumTurns || history.Any(turn => turn.Results.Any(value => !value.Success)))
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
                        : await _tools.ExecuteAsync(request, call, timeout.Token);
                    if (output.Id != call.Id) throw new InvalidDataException("本机工具返回了不匹配的身份。");
                    outputs.Add(output);
                }
                history.Add(new(calls, [.. outputs], result.ProviderContinuation));
                LocalTools.ValidateHistory([.. history]);
            }
            var failedTool = history.SelectMany(turn => turn.Results).FirstOrDefault(value => !value.Success);
            if (failedTool is not null)
                throw new InvalidOperationException(failedTool.Output + "\n剩余计划未执行；已完成的系统操作可能保留。");
            timeout.Token.ThrowIfCancellationRequested();
            _conversation.Remember(request, result.Plan);
            return result.Plan;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            const string message = "AI网关请求超时，剩余计划未执行；已完成的系统操作可能保留，上游可能已有用量。";
            _conversation.RememberFailure(request, message); throw new TimeoutException(message);
        }
        catch (OperationCanceledException)
        { _conversation.RememberFailure(request, "请求已取消，剩余计划未执行；已完成的系统操作可能保留，上游可能已有用量。"); throw; }
        catch (Exception)
        { _conversation.RememberFailure(request, "网关请求失败，剩余计划未执行；已完成的系统操作可能保留。"); throw; }
    }
}
