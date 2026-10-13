using System.Text.Encodings.Web;
using System.Text.Json;
using System.IO;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Semantic context belongs to this planner instance; it is never a desktop setting.
internal sealed class PlannerConversation
{
    internal const int MaxTurns = 12;
    internal const int MaxCharacters = 32_768;
    private readonly List<Turn> _turns = [];
    private readonly object _gate = new();
    private readonly ConversationFile<Turn[]>? _file;
    public string Warning => _file?.Warning ?? "";
    private static readonly JsonSerializerOptions Options = new(JsonData.Options)
    { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private sealed record Turn(string Request, string Reply, string PlannedActions, string Outcome, bool Pending = false);
    public PlannerConversation(string? dataRoot = null)
    {
        if (dataRoot is null) return;
        _file = new(Path.Combine(dataRoot, "planner-context.json"), "AI上下文", 262_144,
            turns => turns.Length <= MaxTurns && turns.All(turn => turn is not null && turn.Request is { Length: <= 2200 } &&
                turn.Reply is { Length: <= 1200 } && turn.PlannedActions is { Length: <= 1200 } && turn.Outcome is { Length: <= 1200 }));
        foreach (var turn in _file.Load([]))
            _turns.Add(turn.Pending ? turn with { Pending = false, Outcome = "上次运行在该请求完成前结束，执行结果未确认；不能假定系统操作成功或回滚。" } : turn);
        Trim();
    }
    private static string Limit(string value, int length) => value.Length <= length ? value : value[..length] + "…（较早内容已缩短）";

    public string Describe() { lock (_gate) return Serialize(); }
    public void Begin(string request) => Add(new(Limit(request, 2000), "", "[]", "请求已接收，执行结果尚未确认。", true));
    public void Remember(string request, ActionPlan plan) => CompleteOrAdd(new(Limit(request, 2000), Limit(plan.Reply ?? "", 1000),
        Limit(JsonSerializer.Serialize(plan.Actions, Options), 1000), plan.Actions.Length == 0 ? "工具轮正常结束，没有本地组件动作。" : "已规划，本地动作尚未执行。", plan.Actions.Length != 0));
    public void RememberFailure(string request, string outcome) => CompleteOrAdd(new(Limit(request, 2000), "", "[]", Limit(outcome, 1000)));
    public void RecordOutcome(string request, string outcome)
    {
        lock (_gate)
        {
            if (_turns.Count == 0 || _turns[^1].Request != Limit(request, 2000)) return;
            _turns[^1] = _turns[^1] with { Outcome = Limit(outcome, 1000), Pending = false };
            Trim();
            Save();
        }
    }
    public void Clear() { lock (_gate) { _turns.Clear(); Save(); } }
    private void Add(Turn turn) { lock (_gate) { _turns.Add(turn); Trim(); Save(); } }
    private void CompleteOrAdd(Turn turn)
    {
        lock (_gate)
        {
            if (_turns.Count > 0 && _turns[^1].Pending && _turns[^1].Request == turn.Request) _turns[^1] = turn;
            else _turns.Add(turn);
            Trim(); Save();
        }
    }
    private void Save() => _file?.TrySave([.. _turns]);
    private string Serialize() => JsonSerializer.Serialize(_turns, Options);
    private void Trim()
    {
        while (_turns.Count > MaxTurns || (_turns.Count > 1 && Serialize().Length > MaxCharacters)) _turns.RemoveAt(0);
    }
}
