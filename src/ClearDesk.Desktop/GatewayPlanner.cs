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
    public GatewayPlanner(GatewayClient client, string dataRoot, Func<AgentVariant> variant,
        Func<string>? icons = null, Func<string>? looks = null, Func<string[]>? dockIds = null, TimeSpan? timeout = null)
    {
        _client = client; _variant = variant; _icons = icons; _looks = looks; _dockIds = dockIds;
        _conversation = new(Path.Combine(dataRoot, "gateway-context"));
        _timeout = timeout ?? TimeSpan.FromSeconds(105);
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
            _looks?.Invoke() ?? "底栏和模板未接入。", _dockIds?.Invoke() ?? DockSettings.AllowedItems);
        GatewayValidation.Request(input);
        _conversation.Begin(request);
        try
        {
            var result = await _client.PlanAsync(input, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            _conversation.Remember(request, result.Plan);
            return result.Plan;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            const string message = "AI网关请求超时，本机没有执行该计划；上游可能已有用量。";
            _conversation.RememberFailure(request, message); throw new TimeoutException(message);
        }
        catch (OperationCanceledException)
        { _conversation.RememberFailure(request, "请求已取消，本机没有执行该计划；上游可能已有用量。"); throw; }
        catch (Exception)
        { _conversation.RememberFailure(request, "网关请求失败，本机没有执行该计划。"); throw; }
    }
}
